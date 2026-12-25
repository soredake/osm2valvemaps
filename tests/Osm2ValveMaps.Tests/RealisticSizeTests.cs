using System.Globalization;
using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

/// <summary>Tests for the real-world size defaults (lane widths, tree allometry, track ballast).</summary>
public class RealisticSizeTests
{
	[Fact]
	public void LaneAndRoadWidths_MatchRealRoadClasses()
	{
		Assert.Equal(3.75, RealisticDimensions.LaneWidthMeters("motorway"));
		Assert.Equal(3.75, RealisticDimensions.LaneWidthMeters("trunk"));
		Assert.Equal(3.5, RealisticDimensions.LaneWidthMeters("primary"));
		Assert.Equal(3.5, RealisticDimensions.LaneWidthMeters("secondary"));
		Assert.Equal(3.25, RealisticDimensions.LaneWidthMeters("tertiary"));
		Assert.Equal(3.0, RealisticDimensions.LaneWidthMeters("residential"));
		Assert.Equal(3.0, RealisticDimensions.LaneWidthMeters("service"));

		Assert.Equal(15.0, RealisticDimensions.DefaultRoadWidthMeters("motorway"));
		Assert.Equal(9.5, RealisticDimensions.DefaultRoadWidthMeters("primary"));
		Assert.Equal(7.5, RealisticDimensions.DefaultRoadWidthMeters("secondary"));
		Assert.Equal(6.5, RealisticDimensions.DefaultRoadWidthMeters("residential"));
		Assert.Equal(3.5, RealisticDimensions.DefaultRoadWidthMeters("service"));
		Assert.Equal(2.5, RealisticDimensions.DefaultRoadWidthMeters("footway"));
		Assert.Equal(2.0, RealisticDimensions.DefaultRoadWidthMeters("cycleway"));
	}

	[Fact]
	public void TreeDimensions_ScaleWithHeightAndClamp()
	{
		Assert.Equal(10.0, RealisticDimensions.TreeHeightMeters(null));
		Assert.Equal(3.0, RealisticDimensions.TreeHeightMeters(3));
		Assert.Equal(1.0, RealisticDimensions.TreeHeightMeters(0.2));
		Assert.Equal(40.0, RealisticDimensions.TreeHeightMeters(90));

		// Sapling: thin trunk, narrow crown. Mature tree: both scale up roughly linearly.
		Assert.Equal(0.096, RealisticDimensions.TreeTrunkRadiusMeters(3), precision: 6);
		Assert.Equal(0.81, RealisticDimensions.TreeCanopyRadiusMeters(3), precision: 6);
		Assert.Equal(0.32, RealisticDimensions.TreeTrunkRadiusMeters(10), precision: 6);
		Assert.Equal(2.7, RealisticDimensions.TreeCanopyRadiusMeters(10), precision: 6);
		Assert.Equal(0.45, RealisticDimensions.TreeTrunkRadiusMeters(30));
		Assert.Equal(6.5, RealisticDimensions.TreeCanopyRadiusMeters(30));
		Assert.True(RealisticDimensions.TreeCanopyRadiusMeters(20) > RealisticDimensions.TreeCanopyRadiusMeters(5));
	}

	[Fact]
	public void TreeCanopyTiers_AreOneSharedShape()
	{
		// Every exporter draws the crown from this single list, so the tier count and
		// the ring radii cannot drift apart between the .map and the .obj.
		double height = 12;
		IReadOnlyList<RealisticDimensions.TreeCanopyTier> tiers = RealisticDimensions.TreeCanopyTiers(height);
		Assert.Equal(2, tiers.Count);
		double crown = RealisticDimensions.TreeCanopyRadiusMeters(height);
		Assert.Equal(crown, tiers[0].BottomRadiusMeters, precision: 6);
		Assert.Equal(crown * 0.73, tiers[0].TopRadiusMeters, precision: 6);
		Assert.Equal(crown * 0.13, tiers[1].TopRadiusMeters, precision: 6);
		Assert.Equal(tiers[0].TopRadiusMeters, tiers[1].BottomRadiusMeters, precision: 6);
		Assert.Equal(0.3 * height, tiers[0].BottomMeters, precision: 6);
		Assert.Equal(0.58 * height, tiers[0].TopMeters, precision: 6);
		Assert.Equal(tiers[0].TopMeters, tiers[1].BottomMeters, precision: 6);
		Assert.Equal(height, tiers[^1].TopMeters, precision: 6);
		Assert.Equal(RealisticDimensions.TreeTrunkHeightFraction, 0.45);

		// The OBJ exporter draws the same list: crown top at tree height, widest ring = 2 × crown radius.
		List<Vec3> tree = ExportLayerVertices("""
			  <node id="1" lat="0.0005" lon="0.0005"><tag k="natural" v="tree"/><tag k="height" v="12"/></node>
			""");
		Assert.Equal(height, tree.Max(v => v.Y), precision: 2);
		Assert.Equal(crown * 2, tree.Max(v => v.X) - tree.Min(v => v.X), precision: 1);
		Assert.Equal(crown * 2, tree.Max(v => v.Z) - tree.Min(v => v.Z), precision: 1);
	}

	[Fact]
	public void RailwayBallast_TramSlabNarrowerThanRailBallast()
	{
		// Odessa tram gauge 1.524 m on a street slab; standard-gauge rail on ballast needs shoulders.
		Assert.Equal(2.724, RealisticDimensions.RailwayBallastWidthMeters(1.524, "tram"), precision: 6);
		Assert.Equal(2.635, RealisticDimensions.RailwayBallastWidthMeters(1.435, "light_rail"), precision: 6);
		Assert.Equal(4.235, RealisticDimensions.RailwayBallastWidthMeters(1.435, "rail"), precision: 6);
		Assert.Equal(3.035, RealisticDimensions.RailwayBallastWidthMeters(1.435, null), precision: 6);
	}

	private static MapLayout LayoutForRoad(string highwayType, string extraTags)
	{
		string xml = $$"""
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
			  <node id="1" lat="0.0005" lon="0.0005"/>
			  <node id="2" lat="0.0005" lon="0.0006"/>
			  <way id="20">
			    <nd ref="1"/><nd ref="2"/>
			    <tag k="highway" v="{{highwayType}}"/>{{extraTags}}
			  </way>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		return MapLayout.Build(map, projection);
	}

	[Fact]
	public void RoadWidths_ExplicitWidthWinsLanesScaleDefaultsApply()
	{
		// Explicit width tag wins over everything.
		Assert.Equal(6.0, Assert.Single(LayoutForRoad("residential", """<tag k="width" v="6"/><tag k="lanes" v="2"/>""").Roads).Width);
		// Lanes × real lane width for the class.
		Assert.Equal(6.0, Assert.Single(LayoutForRoad("residential", """<tag k="lanes" v="2"/>""").Roads).Width);
		Assert.Equal(7.0, Assert.Single(LayoutForRoad("primary", """<tag k="lanes" v="2"/>""").Roads).Width);
		Assert.Equal(15.0, Assert.Single(LayoutForRoad("motorway", """<tag k="lanes" v="4"/>""").Roads).Width);
		// No tags: realistic default carriageway widths.
		Assert.Equal(6.5, Assert.Single(LayoutForRoad("residential", "").Roads).Width);
		Assert.Equal(15.0, Assert.Single(LayoutForRoad("motorway", "").Roads).Width);
		Assert.Equal(2.0, Assert.Single(LayoutForRoad("cycleway", "").Roads).Width);
	}

	private static double ObjMaxRadiusMeters(string objPath)
	{
		double max = 0;
		foreach (string line in File.ReadLines(objPath))
		{
			if (!line.StartsWith("v ", StringComparison.Ordinal))
				continue;
			string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			double x = double.Parse(parts[1], CultureInfo.InvariantCulture);
			double z = double.Parse(parts[3], CultureInfo.InvariantCulture);
			double radiusUnits = Math.Sqrt((x * x) + (z * z));
			max = Math.Max(max, radiusUnits);
		}
		// OBJ vertices are written in Hammer units at the default 30 units per metre.
		return max / MapOptions.BaseUnitsPerMeter;
	}

	private static (string ObjPath, TempDirectory Temp) ExportSingleTreeObj(double taggedHeight)
	{
		var temp = new TempDirectory();
		string xml = $$"""
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
			  <node id="1" lat="0.0005" lon="0.0005">
			    <tag k="natural" v="tree"/><tag k="height" v="{{taggedHeight.ToString(CultureInfo.InvariantCulture)}}"/>
			  </node>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection);
		string objPath = temp.File("tree.obj");
		ObjExporter.Export(objPath, layout, new MapOptions());
		return (objPath, temp);
	}

	[Fact]
	public void ObjTree_CrownScalesWithTaggedHeight()
	{
		(string saplingPath, TempDirectory saplingTemp) = ExportSingleTreeObj(3);
		using (saplingTemp)
			Assert.Equal(0.81, ObjMaxRadiusMeters(saplingPath), precision: 1);

		(string maturePath, TempDirectory matureTemp) = ExportSingleTreeObj(24);
		using (matureTemp)
			Assert.Equal(6.48, ObjMaxRadiusMeters(maturePath), precision: 1);
	}

	/// <summary>Vertices of a one-feature OSM export in metres (OBJ keeps map units: 30 per metre).</summary>
	private static List<Vec3> ExportLayerVertices(string body)
	{
		string xml = $$"""
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
			{{body}}
			</osm>
			""";
		using var temp = new TempDirectory();
		OsmMap map = OsmReader.LoadXml(xml);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection);
		string objPath = temp.File("layer.obj");
		ObjExporter.Export(objPath, layout, new MapOptions());

		var vertices = new List<Vec3>();
		foreach (string line in File.ReadLines(objPath))
		{
			if (!line.StartsWith("v ", StringComparison.Ordinal))
				continue;
			string[] parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			vertices.Add(new Vec3(
				double.Parse(parts[1], CultureInfo.InvariantCulture) / MapOptions.BaseUnitsPerMeter,
				double.Parse(parts[2], CultureInfo.InvariantCulture) / MapOptions.BaseUnitsPerMeter,
				double.Parse(parts[3], CultureInfo.InvariantCulture) / MapOptions.BaseUnitsPerMeter));
		}

		return vertices;
	}

	/// <summary>Vertices whose height (OBJ is Y-up) falls inside a band.</summary>
	private static List<Vec3> Band(List<Vec3> vertices, double minHeight, double maxHeight)
		=> vertices.Where(v => v.Y >= minHeight - 1e-6 && v.Y <= maxHeight + 1e-6).ToList();

	private static double XExtent(List<Vec3> vertices) => vertices.Max(v => v.X) - vertices.Min(v => v.X);

	private static double ZExtent(List<Vec3> vertices) => vertices.Max(v => v.Z) - vertices.Min(v => v.Z);

	[Fact]
	public void PowerLine_HangsAtEightMetres_TrolleyWireAtFiveAndAHalf()
	{
		// A real distribution line runs 7-9 m over the road; a trolleybus contact wire 5-6 m.
		List<Vec3> line = ExportLayerVertices("""
			  <node id="1" lat="0.0005" lon="0.0005"/>
			  <node id="2" lat="0.0005" lon="0.0006"/>
			  <way id="20"><nd ref="1"/><nd ref="2"/><tag k="power" v="line"/><tag k="voltage" v="10000"/></way>
			""");
		Assert.Equal(8.0, line.Max(v => v.Y), precision: 1);
		Assert.Equal(7.92, line.Min(v => v.Y), precision: 1);
		Assert.Equal(0.08, ZExtent(line), precision: 1);
		Assert.Equal(11.0, XExtent(line), precision: 0);

		List<Vec3> trolley = ExportLayerVertices("""
			  <node id="1" lat="0.0005" lon="0.0005"/>
			  <node id="2" lat="0.0005" lon="0.0006"/>
			  <way id="21"><nd ref="1"/><nd ref="2"/><tag k="highway" v="residential"/><tag k="trolley_wire" v="yes"/></way>
			""");
		Assert.Equal(5.5, trolley.Max(v => v.Y), precision: 1);
	}

	[Fact]
	public void PowerPole_IsEightMetresWithCrossarmAtTop()
	{
		// A wooden/concrete distribution pole is 8-10 m with the crossarm just below the top.
		List<Vec3> pole = ExportLayerVertices("""
			  <node id="1" lat="0.0005" lon="0.0005"><tag k="man_made" v="pole"/></node>
			""");
		Assert.Equal(8.0, pole.Max(v => v.Y), precision: 1);
		List<Vec3> crossarm = Band(pole, 7.1, 7.25);
		Assert.NotEmpty(crossarm);
		Assert.Equal(1.8, XExtent(crossarm), precision: 2);
		Assert.Equal(0.15, ZExtent(crossarm), precision: 2);
	}

	[Fact]
	public void TrafficSignal_MastFiveMetres_HeadAtDriverEyeHeight()
	{
		// Signal heads sit about 4 m up, visible to a 1.2 m eye height at 20 m; masts run 4-6 m.
		List<Vec3> signal = ExportLayerVertices("""
			  <node id="1" lat="0.0005" lon="0.0005"><tag k="highway" v="traffic_signals"/></node>
			""");
		Assert.Equal(5.0, signal.Max(v => v.Y), precision: 1);
		List<Vec3> head = Band(signal, 3.65, 4.75);
		Assert.NotEmpty(head);
		Assert.Equal(0.4, XExtent(head), precision: 2);
	}

	[Fact]
	public void StopSign_PostTwoPointFourMetres_PlateAtHeadHeight()
	{
		// A road sign post is 2-3 m tall with the plate starting about 1.9 m up.
		List<Vec3> sign = ExportLayerVertices("""
			  <node id="1" lat="0.0005" lon="0.0005"><tag k="highway" v="stop"/></node>
			""");
		Assert.Equal(2.65, sign.Max(v => v.Y), precision: 2);
		Assert.Equal(0.12, XExtent(Band(sign, 0, 1.85)), precision: 2);
		Assert.Equal(0.75, XExtent(Band(sign, 1.9, 2.65)), precision: 2);
	}

	[Fact]
	public void AmenityMarker_IsAManHeightPost()
	{
		List<Vec3> bench = ExportLayerVertices("""
			  <node id="1" lat="0.0005" lon="0.0005"><tag k="amenity" v="bench"/></node>
			""");
		Assert.Equal(1.0, bench.Max(v => v.Y), precision: 2);
		Assert.Equal(0.4, XExtent(bench), precision: 2);
		Assert.Equal(0.4, ZExtent(bench), precision: 2);
	}
}
