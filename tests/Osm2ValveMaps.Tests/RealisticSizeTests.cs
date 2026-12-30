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

		Assert.Equal(11.0, RealisticDimensions.DefaultRoadWidthMeters("motorway"));
		Assert.Equal(8.0, RealisticDimensions.DefaultRoadWidthMeters("primary"));
		Assert.Equal(7.0, RealisticDimensions.DefaultRoadWidthMeters("secondary"));
		Assert.Equal(5.0, RealisticDimensions.DefaultRoadWidthMeters("residential"));
		Assert.Equal(5.0, RealisticDimensions.DefaultRoadWidthMeters("service"));
		Assert.Equal(3.0, RealisticDimensions.SidewalkWidthFor("primary"));
		Assert.Equal(2.5, RealisticDimensions.SidewalkWidthFor("secondary"));
		Assert.Equal(2.0, RealisticDimensions.SidewalkWidthFor("residential"));
		Assert.Equal(2.5, RealisticDimensions.DefaultRoadWidthMeters("footway"));
		Assert.Equal(2.0, RealisticDimensions.DefaultRoadWidthMeters("cycleway"));
	}

	[Fact]
	public void TreeDimensions_ScaleWithHeightAndClamp()
	{
		Assert.Equal(12.0, RealisticDimensions.TreeHeightMeters(null));
		Assert.Equal(3.0, RealisticDimensions.TreeHeightMeters(3));
		Assert.Equal(1.0, RealisticDimensions.TreeHeightMeters(0.2));
		Assert.Equal(40.0, RealisticDimensions.TreeHeightMeters(90));

		// Sapling: thin trunk, narrow crown. Mature tree: both scale up roughly linearly.
		Assert.Equal(0.051, RealisticDimensions.TreeTrunkRadiusMeters(3), precision: 6);
		Assert.Equal(0.75, RealisticDimensions.TreeCanopyRadiusMeters(3), precision: 6);
		Assert.Equal(0.17, RealisticDimensions.TreeTrunkRadiusMeters(10), precision: 6);
		Assert.Equal(2.5, RealisticDimensions.TreeCanopyRadiusMeters(10), precision: 6);
		Assert.Equal(0.45, RealisticDimensions.TreeTrunkRadiusMeters(30));
		Assert.Equal(6.5, RealisticDimensions.TreeCanopyRadiusMeters(30));
		Assert.True(RealisticDimensions.TreeCanopyRadiusMeters(20) > RealisticDimensions.TreeCanopyRadiusMeters(5));
	}

	[Fact]
	public void TreeCrown_IsOneSharedShape()
	{
		// Every exporter draws the crown from this one shape, so the .map and the .obj agree.
		double height = 12;
		RealisticDimensions.TreeCrown crown = RealisticDimensions.TreeCrownFor(height);
		Assert.Equal(2, RealisticDimensions.TreeBrushCount);
		double radius = RealisticDimensions.TreeCanopyRadiusMeters(height);
		Assert.Equal(radius, crown.BottomRadiusMeters, precision: 6);
		Assert.Equal(radius * 0.13, crown.TopRadiusMeters, precision: 6);
		Assert.Equal(0.3 * height, crown.BottomMeters, precision: 6);
		Assert.Equal(height, crown.TopMeters, precision: 6);
		Assert.Equal(RealisticDimensions.TreeTrunkHeightFraction, 0.45);

		// The OBJ exporter draws the same shape: crown top at tree height, widest ring = 2 × radius.
		List<Vec3> tree = ExportLayerVertices("""
			  <node id="1" lat="0.0005" lon="0.0005"><tag k="natural" v="tree"/><tag k="height" v="12"/></node>
			""");
		Assert.Equal(height, tree.Max(v => v.Y), precision: 2);
		Assert.Equal(radius * 2, tree.Max(v => v.X) - tree.Min(v => v.X), precision: 1);
		Assert.Equal(radius * 2, tree.Max(v => v.Z) - tree.Min(v => v.Z), precision: 1);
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
		Assert.Equal(5.0, Assert.Single(LayoutForRoad("residential", "").Roads).Width);
		Assert.Equal(11.0, Assert.Single(LayoutForRoad("motorway", "").Roads).Width);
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
		// OBJ vertices use the source profile's Hammer scale; profile selection changes HU/m.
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
			Assert.Equal(0.75, ObjMaxRadiusMeters(saplingPath), precision: 1);

		(string maturePath, TempDirectory matureTemp) = ExportSingleTreeObj(24);
		using (matureTemp)
			Assert.Equal(6.0, ObjMaxRadiusMeters(maturePath), precision: 1);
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
	public void StopSign_UsesReferencePostAndPlateDimensions()
	{
		// Reference: 3.5 m pole, 0.7 m plate with bottom 2.2 m above the road.
		List<Vec3> sign = ExportLayerVertices("""
			  <node id="1" lat="0.0005" lon="0.0005"><tag k="highway" v="stop"/></node>
			""");
		Assert.Equal(3.5, sign.Max(v => v.Y), precision: 2);
		Assert.Equal(0.12, XExtent(Band(sign, 0, 2.1)), precision: 2);
		Assert.Equal(0.7, XExtent(Band(sign, 2.2, 2.9)), precision: 2);
	}

	[Fact]
	public void Bench_HasRealisticSeatAndBack()
	{
		// Park bench: 1.8 m long, 0.5 m deep seat at 0.45 m, backrest top at 0.9 m.
		List<Vec3> bench = ExportLayerVertices("""
			  <node id="1" lat="0.0005" lon="0.0005"><tag k="amenity" v="bench"/></node>
			""");
		Assert.Equal(RealisticDimensions.BenchBackHeightMeters, bench.Max(v => v.Y), precision: 2);
		Assert.Equal(1.8, XExtent(bench), precision: 2);
		Assert.Equal(0.5, ZExtent(bench), precision: 2);
		List<Vec3> seat = Band(bench, 0.39, 0.45);
		Assert.NotEmpty(seat);
		Assert.Equal(1.8, XExtent(seat), precision: 2);
		Assert.Equal(0.5, ZExtent(seat), precision: 2);
	}

	[Fact]
	public void Cafe_HasTableAndParasol()
	{
		// Cafe terrace: 0.8 m table at 0.75 m under a 2.6 m parasol at 2.2 m.
		List<Vec3> cafe = ExportLayerVertices("""
			  <node id="1" lat="0.0005" lon="0.0005"><tag k="amenity" v="cafe"/></node>
			""");
		Assert.Equal(RealisticDimensions.CafeParasolHeightMeters, cafe.Max(v => v.Y), precision: 2);
		List<Vec3> canopy = Band(cafe, 2.08, 2.2);
		Assert.NotEmpty(canopy);
		Assert.Equal(2.6, XExtent(canopy), precision: 2);
		Assert.Equal(2.6, ZExtent(canopy), precision: 2);
		List<Vec3> table = Band(cafe, 0.7, 0.75);
		Assert.NotEmpty(table);
		Assert.Equal(0.8, XExtent(table), precision: 2);
		Assert.Equal(0.8, ZExtent(table), precision: 2);
		List<Vec3> chairBacks = Band(cafe, 0.85, 0.95);
		Assert.NotEmpty(chairBacks);
		Assert.Equal(2 * (RealisticDimensions.CafeChairBackCenterMeters + RealisticDimensions.CafeChairBackThicknessMeters * 0.5), XExtent(chairBacks), precision: 2);
		Assert.Equal(RealisticDimensions.CafeChairSeatSizeMeters, ZExtent(chairBacks), precision: 2);
	}

	[Fact]
	public void StreetProps_HaveRealisticExtents()
	{
		AssertProp("amenity", "toilets", maxHeight: 2.55, x: 1.9, z: 1.9);
		AssertProp("amenity", "waste_disposal", maxHeight: 0.9, x: 0.5, z: 0.5);
		AssertProp("historic", "memorial", maxHeight: 2.2, x: 1.2, z: 0.8);
		AssertProp("tourism", "artwork", maxHeight: 2.1, x: 1.0, z: 1.0);
		AssertProp("barrier", "bollard", maxHeight: 1.0, x: 0.16, z: 0.16);
		AssertProp("barrier", "block", maxHeight: 0.6, x: 1.5, z: 0.6);
		AssertProp("barrier", "kerb", maxHeight: 0.15, x: 1.0, z: 0.2);
		// Shop sign: 2.8 m based pole with an arm carrying a 0.7 x 0.5 m plate.
		AssertProp("amenity", "pharmacy", maxHeight: 2.8, x: 1.05, z: 0.4);
		// Stop position: 3.0 m pole with a 0.5 m flag.
		AssertProp("public_transport", "stop_position", maxHeight: 3.0, x: 0.5, z: 0.08);
		// Park sign: 1.2 m board on two 2.0 m posts.
		AssertProp("leisure", "park", maxHeight: 2.0, x: 1.2, z: 0.08);
	}

	[Fact]
	public void GenericAmenityMarker_IsStillAManHeightPost()
	{
		List<Vec3> marker = ExportLayerVertices("""
			  <node id="1" lat="0.0005" lon="0.0005"><tag k="amenity" v="police"/></node>
			""");
		Assert.Equal(1.0, marker.Max(v => v.Y), precision: 2);
		Assert.Equal(0.4, XExtent(marker), precision: 2);
		Assert.Equal(0.4, ZExtent(marker), precision: 2);
	}

	[Fact]
	public void EverythingElseProps_HaveRealisticExtents()
	{
		// Amenities
		AssertProp("amenity", "drinking_water", maxHeight: 0.95, x: 0.55, z: 0.55);
		AssertProp("amenity", "vending_machine", maxHeight: 1.85, x: 0.95, z: 0.85);
		AssertProp("amenity", "atm", maxHeight: 1.65, x: 0.75, z: 0.70);
		AssertProp("amenity", "recycling", maxHeight: 1.23, x: 1.36, z: 1.06);
		AssertProp("amenity", "bicycle_parking", maxHeight: 0.85, x: 1.3, z: 0.08);
		AssertProp("amenity", "shelter", maxHeight: 2.52, x: 3.8, z: 2.6);
		AssertProp("amenity", "fountain", maxHeight: 1.43, x: 1.8, z: 1.8);
		AssertProp("leisure", "picnic_table", maxHeight: 0.72, x: 1.8, z: 1.38);
		// Man-made structures (default sizes without a height tag)
		AssertProp("man_made", "mast", maxHeight: 25.0, x: 0.9, z: 0.8);
		AssertProp("man_made", "chimney", maxHeight: 15.0, x: 0.9, z: 0.9);
		AssertProp("man_made", "water_tower", maxHeight: 6.0, x: 3.5, z: 3.5);
		AssertProp("man_made", "silo", maxHeight: 8.0, x: 3.0, z: 3.0);
		AssertProp("man_made", "storage_tank", maxHeight: 3.0, x: 3.3, z: 3.3);
		AssertProp("man_made", "water_well", maxHeight: 2.2, x: 1.6, z: 1.4);
		AssertProp("man_made", "lighthouse", maxHeight: 15.0, x: 2.0, z: 2.0);
		AssertProp("man_made", "crane", maxHeight: 20.0, x: 10.5, z: 1.2);
		// Historic and religious
		AssertProp("historic", "wayside_cross", maxHeight: 2.6, x: 1.1, z: 0.7);
		AssertProp("historic", "wayside_shrine", maxHeight: 2.1, x: 1.2, z: 0.9);
		AssertProp("historic", "pyramid", maxHeight: 3.6, x: 4.0, z: 4.0);
		AssertProp("man_made", "summit_cross", maxHeight: 3.5, x: 1.4, z: 0.9);
		// Emergency, advertising and signage
		AssertProp("emergency", "fire_hydrant", maxHeight: 0.8, x: 0.48, z: 0.28);
		AssertProp("advertising", "billboard", maxHeight: 6.9, x: 4.5, z: 0.2);
		AssertProp("advertising", "column", maxHeight: 3.2, x: 1.5, z: 1.5);
		AssertProp("advertising", "poster_box", maxHeight: 2.1, x: 1.2, z: 0.2);
		AssertProp("man_made", "flagpole", maxHeight: 8.0, x: 1.79, z: 0.5);
		AssertProp("tourism", "information", maxHeight: 2.0, x: 1.2, z: 0.08);
		AssertProp("highway", "street_lamp", maxHeight: 6.0, x: 1.51, z: 0.26);
		// Power family
		AssertProp("power", "tower", maxHeight: 25.0, x: 3.0, z: 1.0);
		AssertProp("power", "generator", maxHeight: 80.0, x: 1.88, z: 16.0, extraTags: "<tag k=\"generator:source\" v=\"wind\"/>");
		AssertProp("power", "generator", maxHeight: 0.92, x: 2.8, z: 1.8, extraTags: "<tag k=\"generator:source\" v=\"solar\"/>");
	}

	[Fact]
	public void NewProps_HonourTaggedHeight()
	{
		List<Vec3> mast = ExportLayerVertices("""
		  <node id="1" lat="0.0005" lon="0.0005"><tag k="man_made" v="mast"/><tag k="height" v="42"/></node>
		  """);
		Assert.Equal(42.0, mast.Max(v => v.Y), precision: 1);
	}
	private static void AssertProp(string key, string value, double maxHeight, double x, double z, string extraTags = "")
	{
		List<Vec3> prop = ExportLayerVertices($$"""
			  <node id="1" lat="0.0005" lon="0.0005"><tag k="{{key}}" v="{{value}}"/>{{extraTags}}</node>
			""");
		Assert.Equal(maxHeight, prop.Max(v => v.Y), precision: 2);
		Assert.Equal(x, XExtent(prop), precision: 2);
		Assert.Equal(z, ZExtent(prop), precision: 2);
	}
}
