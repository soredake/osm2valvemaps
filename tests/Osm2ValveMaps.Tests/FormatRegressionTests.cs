using System.Globalization;
using System.Text.RegularExpressions;

using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

/// <summary>Regression tests for format-level fixes: water brush contents and compiler face-corner limit.</summary>
public class FormatRegressionTests
{
	private const string WaterAndRoundBuildingOsm = """
		<?xml version="1.0" encoding="UTF-8"?>
		<osm version="0.6">
		  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
		  <node id="1" lat="0.0001" lon="0.0001"/>
		  <node id="2" lat="0.0001" lon="0.0002"/>
		  <node id="3" lat="0.0002" lon="0.0002"/>
		  <node id="4" lat="0.0002" lon="0.0001"/>
		  <way id="10">
		    <nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/>
		    <tag k="natural" v="water"/>
		  </way>
		  <node id="100" lat="0.0005" lon="0.0005"/>
		  <node id="101" lat="0.000501" lon="0.0005001"/>
		  <node id="102" lat="0.000502" lon="0.0005005"/>
		  <node id="103" lat="0.0005025" lon="0.0005015"/>
		  <node id="104" lat="0.000502" lon="0.0005025"/>
		  <node id="105" lat="0.000501" lon="0.000503"/>
		  <node id="106" lat="0.0005" lon="0.0005025"/>
		  <node id="107" lat="0.000499" lon="0.0005015"/>
		  <node id="108" lat="0.0004995" lon="0.0005"/>
		  <way id="20">
		    <nd ref="100"/><nd ref="101"/><nd ref="102"/><nd ref="103"/><nd ref="104"/>
		    <nd ref="105"/><nd ref="106"/><nd ref="107"/><nd ref="108"/><nd ref="100"/>
		    <tag k="landuse" v="grass"/>
		  </way>
		</osm>
		""";

	[Fact]
	public void Water_Brush_Uses_Water_Texture_On_Every_Face()
	{
		string map = ExportMap(WaterAndRoundBuildingOsm, out _);
		int waterBrushCount = 0;
		foreach (string brush in ExtractBrushBlocks(map))
		{
			string[] faces = brush.Split('\n', StringSplitOptions.RemoveEmptyEntries)
				.Where(line => line.TrimStart().StartsWith('('))
				.ToArray();
			bool hasWater = faces.Any(face => face.Contains(" !WATER1 ", StringComparison.Ordinal));
			if (!hasWater)
				continue;
			waterBrushCount++;
			Assert.All(faces, face => Assert.Contains(" !WATER1 ", face));
		}
		Assert.True(waterBrushCount >= 1, "A water prism should be written for the natural=water way.");
	}

	[Fact]
	public void Vmf_Water_Brush_Uses_Water_Material_On_Every_Face()
	{
		OsmMap map = OsmReader.LoadXml(WaterAndRoundBuildingOsm);
		var options = new MapOptions { Target = MapTarget.Hl2 };
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection, null, true, true, OsmLayerSet.All);
		string path = Path.Combine(Path.GetTempPath(), $"osm2valvemaps-format-{Guid.NewGuid():N}.vmf");
		string vmf;
		try
		{
			VmfExporter.Export(path, layout, options);
			vmf = File.ReadAllText(path);
		}
		finally
		{
			if (File.Exists(path))
				File.Delete(path);
		}

		const string waterMaterial = "nature/water_canals_water_clear";
		int waterSolidCount = 0;
		foreach (string solid in ExtractVmfSolids(vmf))
		{
			string[] materials = Regex.Matches(solid, @"""material""\s+""([^""]+)""")
				.Select(match => match.Groups[1].Value)
				.ToArray();
			if (!materials.Contains(waterMaterial, StringComparer.Ordinal))
				continue;
			waterSolidCount++;
			Assert.All(materials, material => Assert.Equal(waterMaterial, material));
		}
		Assert.True(waterSolidCount >= 1, "A water solid should be written for the natural=water way.");
	}

	[Fact]
	public void Large_Convex_Footprint_Is_Split_Below_Compiler_Face_Corner_Limit()
	{
		// 24-gon-like ring: without splitting the cap would have > 12 corners.
		var nodes = new System.Text.StringBuilder();
		var refs = new System.Text.StringBuilder();
		for (int i = 0; i < 24; i++)
		{
			double angle = 2 * Math.PI * i / 24;
			double lat = 0.0005 + 0.0001 * Math.Sin(angle);
			double lon = 0.0005 + 0.0001 * Math.Cos(angle);
			nodes.Append($"<node id=\"{i + 1}\" lat=\"{lat.ToString(System.Globalization.CultureInfo.InvariantCulture)}\" lon=\"{lon.ToString(System.Globalization.CultureInfo.InvariantCulture)}\"/>");
			refs.Append($"<nd ref=\"{i + 1}\"/>");
		}
		string osm = $"""
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="0.0003" minlon="0.0003" maxlat="0.0007" maxlon="0.0007"/>
			  {nodes}
			  <way id="10">{refs}<tag k="building" v="yes"/><tag k="height" v="6"/></way>
			</osm>
			""";
		string map = ExportMap(osm, out MapExporter.MapExportResult result);
		Assert.True(result.Brushes > 1, "A 24-corner cap should be split into several convex brushes.");
		foreach (string brush in ExtractBrushBlocks(map))
		{
			int corners = Regex.Matches(brush, @"^\(", RegexOptions.Multiline).Count;
			Assert.InRange(corners, 3, 14);
		}
	}

	[Fact]
	public void Indoor_Passage_Is_Enclosed_With_A_Ceiling_Slab()
	{
		const string osm = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
			  <node id="1" lat="0.0004" lon="0.0004"/>
			  <node id="2" lat="0.0004" lon="0.0005"/>
			  <way id="5"><nd ref="1"/><nd ref="2"/>
			    <tag k="highway" v="service"/><tag k="tunnel" v="building_passage"/><tag k="width" v="3"/>
			  </way>
			</osm>
			""";
		string map = ExportMap(osm, out _);
		// Floor top face + ceiling underside both use the ceiling material.
		int ceilingFaces = map.Split(" C1A0_LABFLRB ", StringSplitOptions.None).Length - 1;
		Assert.True(ceilingFaces >= 2, $"Expected floor and ceiling faces, found {ceilingFaces}.");
	}

	[Fact]
	public void Region_Filter_Uses_Accurate_Centroid_At_Large_Longitude()
	{
		// A small building at longitude -73 must be excluded when its centroid lies ~400 m
		// west of the region. The unshifted shoelace formula loses precision there and used
		// to assign such buildings to the wrong tile (hlbsp crash on NYC tile 75).
		const string osm = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="40.759" minlon="-73.983" maxlat="40.764" maxlon="-73.975"/>
			  <node id="1" lat="40.76170" lon="-73.97700"/>
			  <node id="2" lat="40.76170" lon="-73.97699"/>
			  <node id="3" lat="40.76171" lon="-73.97699"/>
			  <node id="4" lat="40.76171" lon="-73.97700"/>
			  <way id="10"><nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/>
			    <tag k="building" v="yes"/><tag k="height" v="10"/></way>
			  <node id="5" lat="40.76270" lon="-73.98173"/>
			  <node id="6" lat="40.76270" lon="-73.98151"/>
			  <node id="7" lat="40.76275" lon="-73.98151"/>
			  <node id="8" lat="40.76275" lon="-73.98173"/>
			  <way id="20"><nd ref="5"/><nd ref="6"/><nd ref="7"/><nd ref="8"/><nd ref="5"/>
			    <tag k="building" v="yes"/><tag k="height" v="30"/></way>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(osm);
		var region = new GeoBounds(40.7604, 40.7631, -73.9786, -73.9753);
		var projection = new MapProjection(region.CenterLat, region.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection, region, true, true, OsmLayerSet.All);
		PlacedBuilding only = Assert.Single(layout.Buildings);
		Assert.Equal(10, only.Source.Id);
	}

	[Fact]
	public void Valve220_Face_Texture_Axes_Are_In_Plane_And_Orthonormal()
	{
		// A tapered tree crown has sloped side faces. Valve 220 projects textures along
		// the face normal, so its U/V axes must stay inside that plane instead of using a
		// world-vertical V axis that would shear the texture.
		const string osm = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
			  <node id="1" lat="0.0005" lon="0.0005">
			    <tag k="natural" v="tree"/>
			    <tag k="height" v="12"/>
			  </node>
			</osm>
			""";
		string map = ExportMap(osm, out _);
		var facePattern = new Regex(
			@"^\(\s*([-+0-9.eE]+)\s+([-+0-9.eE]+)\s+([-+0-9.eE]+)\s*\)\s*" +
			@"\(\s*([-+0-9.eE]+)\s+([-+0-9.eE]+)\s+([-+0-9.eE]+)\s*\)\s*" +
			@"\(\s*([-+0-9.eE]+)\s+([-+0-9.eE]+)\s+([-+0-9.eE]+)\s*\)\s+" +
			@"(\S+)\s+\[\s*([-+0-9.eE]+)\s+([-+0-9.eE]+)\s+([-+0-9.eE]+)\s+([-+0-9.eE]+)\s*\]\s+" +
			@"\[\s*([-+0-9.eE]+)\s+([-+0-9.eE]+)\s+([-+0-9.eE]+)\s+([-+0-9.eE]+)\s*\]\s+" +
			@"([-+0-9.eE]+)\s+([-+0-9.eE]+)\s+([-+0-9.eE]+)$");

		static double Number(Group group) => double.Parse(group.Value, CultureInfo.InvariantCulture);
		static Vec3 Point(Match match, int first) => new(
			Number(match.Groups[first]),
			Number(match.Groups[first + 1]),
			Number(match.Groups[first + 2]));

		int faces = 0;
		int slopedFaces = 0;
		foreach (string line in map.Split('\n'))
		{
			if (!line.StartsWith("(", StringComparison.Ordinal))
				continue;

			Match match = facePattern.Match(line);
			Assert.True(match.Success, $"Face is not valid Valve 220 syntax: {line}");
			Vec3 a = Point(match, 1);
			Vec3 b = Point(match, 4);
			Vec3 c = Point(match, 7);
			Vec3 u = Point(match, 11);
			Vec3 v = Point(match, 15);
			Vec3 normal = Cross(b - a, c - a).Normalized();

			Assert.InRange(Math.Abs(Vec3.Dot(normal, u)), 0, 1e-4);
			Assert.InRange(Math.Abs(Vec3.Dot(normal, v)), 0, 1e-4);
			Assert.InRange(Math.Abs(Vec3.Dot(u, v)), 0, 1e-4);
			Assert.Equal(1.0, u.Length, 4);
			Assert.Equal(1.0, v.Length, 4);

			if (Math.Abs(normal.Z) is > 0.1 and < 0.9)
				slopedFaces++;
			faces++;
		}

		Assert.True(faces > 0);
		Assert.True(slopedFaces > 0, "The tree crown should produce sloped side faces.");
	}

	private static Vec3 Cross(Vec3 a, Vec3 b) => new(
		(a.Y * b.Z) - (a.Z * b.Y),
		(a.Z * b.X) - (a.X * b.Z),
		(a.X * b.Y) - (a.Y * b.X));

	private static string ExportMap(string osmXml, out MapExporter.MapExportResult result)
	{
		OsmMap map = OsmReader.LoadXml(osmXml);
		var options = new MapOptions { Target = MapTarget.Hl1 };
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection, null, true, true, OsmLayerSet.All);
		string path = Path.Combine(Path.GetTempPath(), $"osm2valvemaps-format-{Guid.NewGuid():N}.map");
		try
		{
			result = MapExporter.Export(path, layout, options);
			return File.ReadAllText(path);
		}
		finally
		{
			if (File.Exists(path))
				File.Delete(path);
		}
	}

	private static List<string> ExtractVmfSolids(string vmf)
	{
		var blocks = new List<string>();
		var current = new System.Text.StringBuilder();
		bool capturing = false;
		int depth = 0;
		foreach (string line in vmf.Split('\n'))
		{
			string trimmed = line.Trim();
			if (!capturing && trimmed == "solid")
			{
				capturing = true;
				current.Clear();
				depth = 0;
			}
			if (!capturing)
				continue;
			current.Append(line).Append('\n');
			if (trimmed == "{")
				depth++;
			else if (trimmed == "}")
			{
				depth--;
				if (depth == 0)
				{
					blocks.Add(current.ToString());
					capturing = false;
				}
			}
		}
		return blocks;
	}

	private static List<string> ExtractBrushBlocks(string map)
	{
		// Solid brushes are { ... } blocks inside world; entities also use braces but
		// have no plane lines, so only blocks that contain a plane line are returned.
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
				if (depth == 2 && current.ToString().Contains("\n(", StringComparison.Ordinal) || (depth == 2 && current.ToString().StartsWith('(')))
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
}
