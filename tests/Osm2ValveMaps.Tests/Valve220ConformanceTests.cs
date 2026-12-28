using System.Globalization;
using System.Text.RegularExpressions;
using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

/// <summary>
/// Valve 220 format conformance: every exported brush must be a closed convex solid whose
/// plane points are clockwise as seen from outside, and the output must stay LF-terminated.
/// </summary>
public class Valve220ConformanceTests
{
	private static readonly Regex FaceLine = new(
		@"^\(\s*([-+0-9.eE]+)\s+([-+0-9.eE]+)\s+([-+0-9.eE]+)\s*\)\s*" +
		@"\(\s*([-+0-9.eE]+)\s+([-+0-9.eE]+)\s+([-+0-9.eE]+)\s*\)\s*" +
		@"\(\s*([-+0-9.eE]+)\s+([-+0-9.eE]+)\s+([-+0-9.eE]+)\s*\)\s+(\S+)\s+" +
		@"\[\s*[-+0-9.eE]+\s+[-+0-9.eE]+\s+[-+0-9.eE]+\s+[-+0-9.eE]+\s*\]\s+" +
		@"\[\s*[-+0-9.eE]+\s+[-+0-9.eE]+\s+[-+0-9.eE]+\s+[-+0-9.eE]+\s*\]\s+" +
		@"[-+0-9.eE]+\s+[-+0-9.eE]+\s+[-+0-9.eE]+$",
		RegexOptions.Compiled);

	[Theory]
	[InlineData("gabled")]
	[InlineData("mansard")]
	[InlineData("skillion")]
	[InlineData("hipped")]
	public void Exported_Brushes_Bound_A_Volume_With_Outward_Clockwise_Faces(string roofShape)
	{
		string map = BuildMap($"<tag k=\"roof:shape\" v=\"{roofShape}\"/><tag k=\"roof:height\" v=\"2\"/>");
		ValidateAllBrushes(map);
	}

	[Fact]
	public void Hidden_Brush_Removal_Preserves_Lf_Newlines()
	{
		const string osm = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
			  <node id="1" lat="0.0005" lon="0.0005"><tag k="natural" v="tree"/><tag k="height" v="12"/></node>
			  <node id="2" lat="0.0005" lon="0.0005"><tag k="natural" v="tree"/><tag k="height" v="12"/></node>
			</osm>
			""";
		using var temp = new TempDirectory();
		string path = temp.File("duplicate-trees.map");
		Export(osm, path, out MapExporter.MapExportResult result);

		Assert.True(result.HiddenBrushesRemoved > 0, "Duplicate trees should produce hidden brushes.");
		string text = File.ReadAllText(path);
		Assert.DoesNotContain('\r', text);
		ValidateAllBrushes(text);
	}

	[Fact]
	public void Shed_Roof_Brush_Starts_At_Eave_Height()
	{
		string map = BuildMap("<tag k=\"roof:shape\" v=\"skillion\"/><tag k=\"roof:height\" v=\"2\"/>");
		double eave = 8.0 * new MapOptions { Target = MapTarget.Hl1 }.UnitsPerMeter;
		double roofMinZ = double.PositiveInfinity;
		int roofBrushes = 0;
		foreach (string brush in BrushBlocks(map))
		{
			var faces = ParseFaces(brush);
			if (!faces.All(face => face.Material == "OUT_ROOF4"))
				continue;
			roofBrushes++;
			roofMinZ = Math.Min(roofMinZ, BrushVertices(faces).Min(vertex => vertex.Z));
		}

		Assert.True(roofBrushes > 0, "The shed roof should be written with the roof material.");
		Assert.Equal(eave, roofMinZ, 2);
		ValidateAllBrushes(map);
	}

	private static string BuildMap(string roofTags)
	{
		string osm = $$"""
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
			  <node id="1" lat="0.00020" lon="0.00020"/>
			  <node id="2" lat="0.00020" lon="0.00050"/>
			  <node id="3" lat="0.00050" lon="0.00050"/>
			  <node id="4" lat="0.00050" lon="0.00020"/>
			  <way id="10">
			    <nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/>
			    <tag k="building" v="yes"/><tag k="height" v="10"/>{{roofTags}}
			  </way>
			  <node id="20" lat="0.00070" lon="0.00070"><tag k="natural" v="tree"/><tag k="height" v="12"/></node>
			</osm>
			""";
		using var temp = new TempDirectory();
		string path = temp.File("roof.map");
		Export(osm, path, out _);
		return File.ReadAllText(path);
	}

	private static void Export(string osm, string path, out MapExporter.MapExportResult result)
	{
		OsmMap map = OsmReader.LoadXml(osm);
		var options = new MapOptions { Target = MapTarget.Hl1 };
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection, null, true, true, OsmLayerSet.All);
		result = MapExporter.Export(path, layout, options);
	}

	private static void ValidateAllBrushes(string map)
	{
		int brushCount = 0;
		foreach (string brush in BrushBlocks(map))
		{
			brushCount++;
			List<Face> faces = ParseFaces(brush);
			Assert.True(faces.Count >= 4, $"Brush {brushCount} has only {faces.Count} faces.");
			List<Vec3> vertices = BrushVertices(faces);
			Assert.True(vertices.Count >= 4, $"Brush {brushCount} does not bound a convex volume ({vertices.Count} vertices).");
			Vec3 center = new(
				vertices.Average(vertex => vertex.X),
				vertices.Average(vertex => vertex.Y),
				vertices.Average(vertex => vertex.Z));

			foreach (Face face in faces)
			{
				if (face.Normal.Length < 1e-6)
					Assert.Fail($"Brush {brushCount} has a degenerate face.");
				double centerSide = Vec3.Dot(face.Normal, center) - face.Distance;
				Assert.True(centerSide < -1e-4,
					$"Brush {brushCount} face {face.Material} is wound inside-out (center side {centerSide:F3}).");
				int onPlane = vertices.Count(vertex => Math.Abs((Vec3.Dot(face.Normal, vertex) - face.Distance)) <= 0.11);
				Assert.True(onPlane >= 3, $"Brush {brushCount} face {face.Material} has only {onPlane} corners on its plane.");
				foreach (Vec3 vertex in vertices)
				{
					double side = Vec3.Dot(face.Normal, vertex) - face.Distance;
					Assert.True(side <= 0.11,
						$"Brush {brushCount} has a vertex outside the face {face.Material} plane (side {side:F3}).");
				}
			}
		}

		Assert.True(brushCount > 0, "The map should contain world brushes.");
	}

	private static List<string> BrushBlocks(string map)
	{
		var blocks = new List<string>();
		var current = new System.Text.StringBuilder();
		int depth = 0;
		foreach (string line in map.Split('\n'))
		{
			string trimmed = line.Trim();
			if (trimmed == "{")
			{
				depth++;
				if (depth == 2)
					current.Clear();
			}
			else if (trimmed == "}")
			{
				if (depth == 2 && current.ToString().Contains('('))
					blocks.Add(current.ToString());
				depth--;
			}
			else if (depth == 2)
			{
				current.Append(line).Append('\n');
			}
		}

		return blocks;
	}

	private static List<Face> ParseFaces(string brush)
	{
		var faces = new List<Face>();
		foreach (string line in brush.Split('\n', StringSplitOptions.RemoveEmptyEntries))
		{
			Match match = FaceLine.Match(line.Trim());
			Assert.True(match.Success, $"Face is not valid Valve 220 syntax: {line}");
			static double Number(Group group) => double.Parse(group.Value, CultureInfo.InvariantCulture);
			static Vec3 Point(Match m, int first) => new(Number(m.Groups[first]), Number(m.Groups[first + 1]), Number(m.Groups[first + 2]));
			Vec3 a = Point(match, 1);
			Vec3 b = Point(match, 4);
			Vec3 c = Point(match, 7);
			// Clockwise from outside means the outward normal is (c - a) x (b - a).
			Vec3 normal = Vec3.Cross(c - a, b - a).Normalized();
			faces.Add(new Face(normal, Vec3.Dot(normal, a), match.Groups[10].Value));
		}

		return faces;
	}

	private static List<Vec3> BrushVertices(List<Face> faces)
	{
		var vertices = new List<Vec3>();
		for (int i = 0; i < faces.Count; i++)
		{
			for (int j = i + 1; j < faces.Count; j++)
			{
				for (int k = j + 1; k < faces.Count; k++)
				{
					if (!TryIntersect(faces[i], faces[j], faces[k], out Vec3 point))
						continue;
					if (faces.All(face => Vec3.Dot(face.Normal, point) - face.Distance <= 0.11))
						vertices.Add(point);
				}
			}
		}

		return vertices;
	}

	private static bool TryIntersect(Face first, Face second, Face third, out Vec3 point)
	{
		Vec3 a = first.Normal, b = second.Normal, c = third.Normal;
		Vec3 crossBC = Vec3.Cross(b, c);
		double determinant = Vec3.Dot(a, crossBC);
		if (Math.Abs(determinant) < 1e-9)
		{
			point = default;
			return false;
		}

		point = (crossBC * first.Distance + Vec3.Cross(c, a) * second.Distance + Vec3.Cross(a, b) * third.Distance) * (1.0 / determinant);
		return double.IsFinite(point.X) && double.IsFinite(point.Y) && double.IsFinite(point.Z);
	}

	private readonly record struct Face(Vec3 Normal, double Distance, string Material);
}
