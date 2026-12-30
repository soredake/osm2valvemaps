using System.Globalization;
using System.Text.RegularExpressions;
using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

/// <summary>
/// Regression tests for the ZHLT CSG coplanar-face failures seen on real OSM exports:
/// exported GoldSrc brushes must not contain degenerate faces or same-direction
/// coplanar face pairs (the error CSG reports as "brush with coplanar faces").
/// </summary>
public class CsgBrushValidityTests
{
	private const string CollinearOsm = """
		<?xml version="1.0" encoding="UTF-8"?>
		<osm version="0.6">
		  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
		  <node id="1" lat="0.00010" lon="0.00010"/>
		  <node id="2" lat="0.00010" lon="0.00030"/>
		  <node id="3" lat="0.00010" lon="0.00050"/>
		  <node id="4" lat="0.00050" lon="0.00050"/>
		  <node id="5" lat="0.00050" lon="0.00010"/>
		  <node id="6" lat="0.00010" lon="0.00060"/>
		  <node id="7" lat="0.00010" lon="0.00075"/>
		  <node id="8" lat="0.00010" lon="0.00090"/>
		  <node id="9" lat="0.00040" lon="0.00090"/>
		  <node id="10" lat="0.00040" lon="0.00060"/>
		  <node id="11" lat="0.00060" lon="0.00010"/>
		  <node id="12" lat="0.00060" lon="0.00025"/>
		  <node id="13" lat="0.00060" lon="0.00040"/>
		  <node id="14" lat="0.00090" lon="0.00040"/>
		  <node id="15" lat="0.00090" lon="0.00010"/>
		  <node id="20" lat="0.00070" lon="0.00055"/>
		  <node id="21" lat="0.00070" lon="0.00075"/>
		  <node id="22" lat="0.00070" lon="0.00095"/>
		  <node id="23" lat="0.00085" lon="0.00055"/>
		  <node id="24" lat="0.00085" lon="0.00075"/>
		  <node id="25" lat="0.00085" lon="0.00095"/>
		  <way id="10">
		    <nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="5"/><nd ref="1"/>
		    <tag k="building" v="yes"/><tag k="height" v="9"/>
		  </way>
		  <way id="11">
		    <nd ref="6"/><nd ref="7"/><nd ref="8"/><nd ref="9"/><nd ref="10"/><nd ref="6"/>
		    <tag k="landuse" v="meadow"/>
		  </way>
		  <way id="12">
		    <nd ref="11"/><nd ref="12"/><nd ref="13"/><nd ref="14"/><nd ref="15"/><nd ref="11"/>
		    <tag k="natural" v="wood"/>
		  </way>
		  <way id="13">
		    <nd ref="20"/><nd ref="21"/><nd ref="22"/>
		    <tag k="highway" v="residential"/><tag k="width" v="6"/>
		  </way>
		  <way id="14">
		    <nd ref="23"/><nd ref="24"/><nd ref="25"/>
		    <tag k="railway" v="tram"/><tag k="gauge" v="1524"/>
		  </way>
		</osm>
		""";

	[Fact]
	public void ExportedMap_HasNoDegenerateOrCoplanarBrushFaces()
	{
		using var temp = new TempDirectory();
		OsmMap map = OsmReader.LoadXml(CollinearOsm);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection, regionBounds: null, importRoads: true, importVegetation: true, layers: null);

		foreach (MapTarget target in new[] { MapTarget.Hl1, MapTarget.Sven })
		{
			string path = temp.File($"collinear-{target}.map");
			MapExporter.Export(path, layout, new MapOptions { Target = target });
			string text = File.ReadAllText(path);

			List<string> violations = FindBrushViolations(text);
			Assert.True(violations.Count == 0,
				$"{target} export has CSG-invalid brushes: {string.Join("; ", violations.Take(5))}");
		}
	}

	[Fact]
	public void ExportedVmf_HasNoDegenerateOrCoplanarBrushFaces()
	{
		using var temp = new TempDirectory();
		OsmMap map = OsmReader.LoadXml(CollinearOsm);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection, regionBounds: null, importRoads: true, importVegetation: true, layers: null);

		string path = temp.File("collinear-hl2.vmf");
		VmfExporter.Export(path, layout, new MapOptions { Target = MapTarget.Hl2 });
		string text = File.ReadAllText(path);

		List<string> violations = FindVmfBrushViolations(text);
		Assert.True(violations.Count == 0,
			$"HL2 VMF export has invalid brushes: {string.Join("; ", violations.Take(5))}");
	}

	private const string NewPointPropsOsm = """
		<?xml version="1.0" encoding="UTF-8"?>
		<osm version="0.6">
		  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
		  <node id="1" lat="0.00028" lon="0.00020"><tag k="amenity" v="drinking_water"/></node>
		  <node id="2" lat="0.00036" lon="0.00020"><tag k="amenity" v="vending_machine"/><tag k="vending" v="drinks"/></node>
		  <node id="3" lat="0.00044" lon="0.00020"><tag k="amenity" v="atm"/></node>
		  <node id="4" lat="0.00052" lon="0.00020"><tag k="amenity" v="recycling"/><tag k="recycling_type" v="container"/></node>
		  <node id="5" lat="0.00060" lon="0.00020"><tag k="amenity" v="bicycle_parking"/><tag k="bicycle_parking" v="stands"/></node>
		  <node id="6" lat="0.00068" lon="0.00020"><tag k="amenity" v="shelter"/><tag k="shelter_type" v="basic_hut"/></node>
		  <node id="7" lat="0.00076" lon="0.00020"><tag k="amenity" v="fountain"/></node>
		  <node id="8" lat="0.00020" lon="0.00030"><tag k="leisure" v="picnic_table"/></node>
		  <node id="9" lat="0.00028" lon="0.00030"><tag k="man_made" v="mast"/><tag k="height" v="40"/></node>
		  <node id="10" lat="0.00036" lon="0.00030"><tag k="man_made" v="chimney"/><tag k="height" v="15"/></node>
		  <node id="11" lat="0.00044" lon="0.00030"><tag k="man_made" v="water_tower"/></node>
		  <node id="12" lat="0.00052" lon="0.00030"><tag k="man_made" v="silo"/></node>
		  <node id="13" lat="0.00060" lon="0.00030"><tag k="man_made" v="storage_tank"/></node>
		  <node id="14" lat="0.00068" lon="0.00030"><tag k="man_made" v="water_well"/></node>
		  <node id="15" lat="0.00076" lon="0.00030"><tag k="man_made" v="lighthouse"/></node>
		  <node id="16" lat="0.00020" lon="0.00040"><tag k="man_made" v="crane"/></node>
		  <node id="17" lat="0.00028" lon="0.00040"><tag k="historic" v="wayside_cross"/></node>
		  <node id="18" lat="0.00036" lon="0.00040"><tag k="historic" v="wayside_shrine"/></node>
		  <node id="19" lat="0.00044" lon="0.00040"><tag k="historic" v="pyramid"/></node>
		  <node id="20" lat="0.00052" lon="0.00040"><tag k="man_made" v="summit_cross"/></node>
		  <node id="21" lat="0.00060" lon="0.00040"><tag k="emergency" v="fire_hydrant"/></node>
		  <node id="22" lat="0.00068" lon="0.00040"><tag k="advertising" v="billboard"/></node>
		  <node id="23" lat="0.00076" lon="0.00040"><tag k="advertising" v="column"/></node>
		  <node id="24" lat="0.00020" lon="0.00050"><tag k="advertising" v="poster_box"/></node>
		  <node id="25" lat="0.00028" lon="0.00050"><tag k="man_made" v="flagpole"/></node>
		  <node id="26" lat="0.00036" lon="0.00050"><tag k="tourism" v="information"/><tag k="information" v="board"/></node>
		  <node id="27" lat="0.00044" lon="0.00050"><tag k="highway" v="street_lamp"/></node>
		  <node id="28" lat="0.00052" lon="0.00050"><tag k="power" v="tower"/></node>
		  <node id="29" lat="0.00060" lon="0.00050"><tag k="power" v="generator"/><tag k="generator:source" v="wind"/><tag k="height" v="90"/></node>
		  <node id="30" lat="0.00068" lon="0.00050"><tag k="power" v="generator"/><tag k="generator:source" v="solar"/></node>
		  <node id="31" lat="0.00076" lon="0.00050"><tag k="entrance" v="yes"/></node>
		</osm>
		""";

	[Fact]
	public void NewPointProps_HaveNoDegenerateOrCoplanarBrushFaces()
	{
		using var temp = new TempDirectory();
		OsmMap map = OsmReader.LoadXml(NewPointPropsOsm);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection, regionBounds: null, importRoads: true, importVegetation: true, layers: null);
		Assert.NotEmpty(layout.Points);

		foreach (MapTarget target in new[] { MapTarget.Hl1, MapTarget.Sven })
		{
			string path = temp.File($"newprops-{target}.map");
			MapExporter.Export(path, layout, new MapOptions { Target = target });
			List<string> violations = FindBrushViolations(File.ReadAllText(path));
			Assert.True(violations.Count == 0,
				$"{target} export has CSG-invalid prop brushes: {string.Join("; ", violations.Take(5))}");
		}

		string vmfPath = temp.File("newprops-hl2.vmf");
		VmfExporter.Export(vmfPath, layout, new MapOptions { Target = MapTarget.Hl2 });
		List<string> vmfViolations = FindVmfBrushViolations(File.ReadAllText(vmfPath));
		Assert.True(vmfViolations.Count == 0,
			$"HL2 VMF export has invalid prop brushes: {string.Join("; ", vmfViolations.Take(5))}");
	}

	private static readonly Regex VmfSolid = new(@"solid\n\{([\s\S]*?)\n\}", RegexOptions.Compiled);

	private static readonly Regex VmfPlane = new(
		@"""plane"" ""\(\s*([-\d.]+) ([-\d.]+) ([-\d.]+)\s*\)\s*\(\s*([-\d.]+) ([-\d.]+) ([-\d.]+)\s*\)\s*\(\s*([-\d.]+) ([-\d.]+) ([-\d.]+)\s*\)""",
		RegexOptions.Compiled);

	private static List<string> FindVmfBrushViolations(string vmfText)
	{
		var violations = new List<string>();
		int brushIndex = 0;
		foreach (Match solid in VmfSolid.Matches(vmfText))
		{
			var faces = new List<(Vec3 P1, Vec3 Normal)>();
			int sideIndex = 0;
			foreach (Match m in VmfPlane.Matches(solid.Groups[1].Value))
			{
				double Num(int g) => double.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);
				var p1 = new Vec3(Num(1), Num(2), Num(3));
				var p2 = new Vec3(Num(4), Num(5), Num(6));
				var p3 = new Vec3(Num(7), Num(8), Num(9));
				Vec3 normal = Cross(p2 - p1, p3 - p1);
				if (normal.Length < 1e-9)
					violations.Add($"brush {brushIndex}, side {sideIndex}: degenerate plane at {p1}");
				else
					faces.Add((p1, normal.Normalized()));
				sideIndex++;
			}

			for (int x = 0; x < faces.Count; x++)
			{
				for (int y = x + 1; y < faces.Count; y++)
				{
					Vec3 nx = faces[x].Normal;
					Vec3 ny = faces[y].Normal;
					if (Vec3.Dot(nx, ny) <= 0)
						continue;
					double maxDiff = Math.Max(
						Math.Abs(nx.X - ny.X),
						Math.Max(Math.Abs(nx.Y - ny.Y), Math.Abs(nx.Z - ny.Z)));
					if (maxDiff > 0.01)
						continue;
					double dist = Math.Abs(Vec3.Dot(nx, faces[y].P1 - faces[x].P1));
					if (dist < 0.5)
						violations.Add($"brush {brushIndex}: coplanar sides {x}/{y} (normal diff {maxDiff:F4}, dist {dist:F3})");
				}
			}
			brushIndex++;
		}
		return violations;
	}

	private static readonly Regex FaceLine = new(
		@"^\(\s*([-\d.]+) ([-\d.]+) ([-\d.]+)\s*\)\s*\(\s*([-\d.]+) ([-\d.]+) ([-\d.]+)\s*\)\s*\(\s*([-\d.]+) ([-\d.]+) ([-\d.]+)\s*\)\s+(\S+)",
		RegexOptions.Compiled);

	private static List<string> FindBrushViolations(string mapText)
	{
		var violations = new List<string>();
		var brushes = new List<List<(Vec3 P1, Vec3 Normal)>>();
		var current = new List<(Vec3, Vec3)>();
		int depth = 0;
		foreach (string rawLine in mapText.Split('\n'))
		{
			string line = rawLine.Trim();
			if (line == "{")
			{
				depth++;
				if (depth == 2)
					current = new List<(Vec3, Vec3)>();
				continue;
			}
			if (line == "}")
			{
				if (depth == 2)
					brushes.Add(current);
				depth--;
				continue;
			}
			if (depth != 2)
				continue;
			Match m = FaceLine.Match(line);
			if (!m.Success)
				continue;
			double Num(int g) => double.Parse(m.Groups[g].Value, CultureInfo.InvariantCulture);
			var p1 = new Vec3(Num(1), Num(2), Num(3));
			var p2 = new Vec3(Num(4), Num(5), Num(6));
			var p3 = new Vec3(Num(7), Num(8), Num(9));
			Vec3 normal = Cross(p2 - p1, p3 - p1);
			if (normal.Length < 1e-9)
				violations.Add($"brush {brushes.Count}: degenerate face at {p1}");
			else
				current.Add((p1, normal.Normalized()));
		}

		for (int b = 0; b < brushes.Count; b++)
		{
			List<(Vec3 P1, Vec3 Normal)> faces = brushes[b];
			for (int x = 0; x < faces.Count; x++)
			{
				for (int y = x + 1; y < faces.Count; y++)
				{
					Vec3 nx = faces[x].Normal;
					Vec3 ny = faces[y].Normal;
					// CSG merges planes whose normals match within ~0.01 per component.
					if (Vec3.Dot(nx, ny) <= 0)
						continue;
					double maxDiff = Math.Max(
						Math.Abs(nx.X - ny.X),
						Math.Max(Math.Abs(nx.Y - ny.Y), Math.Abs(nx.Z - ny.Z)));
					if (maxDiff > 0.01)
						continue;
					double dist = Math.Abs(Vec3.Dot(nx, faces[y].P1 - faces[x].P1));
					if (dist < 0.5)
						violations.Add($"brush {b}: coplanar faces {x}/{y} (normal diff {maxDiff:F4}, dist {dist:F3})");
				}
			}
		}

		return violations;
	}

	private static Vec3 Cross(Vec3 a, Vec3 b) => new(
		a.Y * b.Z - a.Z * b.Y,
		a.Z * b.X - a.X * b.Z,
		a.X * b.Y - a.Y * b.X);
}
