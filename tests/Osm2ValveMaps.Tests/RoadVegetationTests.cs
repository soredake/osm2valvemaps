using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class RoadVegetationTests
{
	private const string RichOsm = """
		<?xml version="1.0" encoding="UTF-8"?>
		<osm version="0.6">
			<bounds minlat="0" maxlat="0.001" minlon="0" maxlon="0.001"/>
			<node id="1" lat="0.0001" lon="0.0001"/>
			<node id="2" lat="0.0001" lon="0.0002"/>
			<node id="3" lat="0.0002" lon="0.0002"/>
			<node id="4" lat="0.0002" lon="0.0001"/>
			<node id="6" lat="0.0003" lon="0.0003"/>
			<node id="7" lat="0.0003" lon="0.0004"/>
			<node id="8" lat="0.0004" lon="0.0004"/>
			<node id="9" lat="0.0004" lon="0.0003"/>
			<node id="30" lat="0.00025" lon="0.00025">
				<tag k="natural" v="tree"/>
				<tag k="height" v="12"/>
				<tag k="species" v="oak"/>
			</node>
			<way id="10">
				<nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/>
				<tag k="building" v="yes"/>
			</way>
			<way id="20">
				<nd ref="1"/><nd ref="2"/>
				<tag k="highway" v="residential"/>
				<tag k="width" v="6"/>
				<tag k="lanes" v="2"/>
				<tag k="name" v="Test Road"/>
			</way>
			<way id="40">
				<nd ref="6"/><nd ref="7"/><nd ref="8"/><nd ref="9"/><nd ref="6"/>
				<tag k="landuse" v="forest"/>
			</way>
		</osm>
		""";

	private static (OsmMap Map, MapLayout Layout) BuildLayout(bool importRoads = true, bool importVegetation = true)
	{
		OsmMap map = OsmReader.LoadXml(RichOsm);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection, importRoads: importRoads, importVegetation: importVegetation);
		return (map, layout);
	}

	[Fact]
	public void OsmReader_LoadsRoadsTreesAndForests()
	{
		OsmMap map = OsmReader.LoadXml(RichOsm);

		OsmRoad road = Assert.Single(map.Roads);
		Assert.Equal(20, road.Id);
		Assert.Equal("residential", road.HighwayType);
		Assert.Equal("Test Road", road.Name);
		Assert.Equal(6.0, road.Width);
		Assert.Equal(2, road.Lanes);
		Assert.Equal(new long[] { 1, 2 }, road.NodeIds);

		Assert.Equal(2, map.Vegetation.Count);
		OsmVegetation tree = Assert.Single(map.Vegetation, item => item.Type == VegetationType.Tree);
		Assert.Equal(30, tree.Id);
		Assert.Equal(12.0, tree.Height);
		Assert.Equal("oak", tree.Species);
		OsmVegetation forest = Assert.Single(map.Vegetation, item => item.Type == VegetationType.Forest);
		Assert.Equal(40, forest.Id);
		Assert.Equal(5, forest.NodeIds.Length);
	}

	[Fact]
	public void MapLayout_ImportTogglesControlRoadsAndVegetation()
	{
		(_, MapLayout included) = BuildLayout();
		(_, MapLayout excluded) = BuildLayout(importRoads: false, importVegetation: false);
		(_, MapLayout roadsOnly) = BuildLayout(importVegetation: false);
		(_, MapLayout vegetationOnly) = BuildLayout(importRoads: false);

		Assert.Single(included.Roads);
		Assert.Equal(6.0, included.Roads[0].Width);
		Assert.Equal(2, included.Roads[0].Centerline.Length);
		Assert.Single(included.Vegetation, veg => veg.Footprint != null);
		Assert.Contains(included.Vegetation, veg => veg.Type == VegetationType.Tree && veg.Footprint == null);
		// The forest footprint also receives scattered trees so wooded areas are not bare terrain.
		Assert.True(included.Vegetation.Count > 2);

		Assert.Empty(excluded.Roads);
		Assert.Empty(excluded.Vegetation);
		Assert.Single(excluded.Buildings);

		Assert.Single(roadsOnly.Roads);
		Assert.Empty(roadsOnly.Vegetation);
		Assert.Empty(vegetationOnly.Roads);
		Assert.Single(vegetationOnly.Vegetation, veg => veg.Footprint != null);
		Assert.True(vegetationOnly.Vegetation.Count > 2);
	}

	[Fact]
	public void MapLayout_ScattersTreesInsideWoodedFootprintsDeterministically()
	{
		(_, MapLayout first) = BuildLayout(importRoads: false);
		(_, MapLayout second) = BuildLayout(importRoads: false);

		PlacedVegetation forest = Assert.Single(first.Vegetation, veg => veg.Footprint != null);
		List<PlacedVegetation> scattered = first.Vegetation
			.Where(veg => veg.Type == VegetationType.Tree && veg.Source.Id == forest.Source.Id)
			.ToList();
		Assert.NotEmpty(scattered);

		foreach (PlacedVegetation tree in scattered)
			Assert.True(PointInPolygon(forest.Footprint!, tree.Position.X, tree.Position.Z));

		Assert.Equal(
			scattered.Select(tree => (tree.Position.X, tree.Position.Z)),
			second.Vegetation
				.Where(veg => veg.Type == VegetationType.Tree && veg.Source.Id == forest.Source.Id)
				.Select(tree => (tree.Position.X, tree.Position.Z)));
	}

	private static bool PointInPolygon(Polygon polygon, double x, double z)
	{
		bool inside = false;
		for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
		{
			Vec3 a = polygon.At(i);
			Vec3 b = polygon.At(j);
			if ((a.Z > z) != (b.Z > z) && x < (b.X - a.X) * (z - a.Z) / (b.Z - a.Z) + a.X)
				inside = !inside;
		}

		return inside;
	}

	[Fact]
	public void MapExporter_WritesRoadsTreesAndForests()
	{
		using var temp = new TempDirectory();
		var options = new MapOptions { Target = MapTarget.Hl1, Wad = "halflife.wad" };
		(_, MapLayout withFeatures) = BuildLayout();
		(_, MapLayout withoutFeatures) = BuildLayout(importRoads: false, importVegetation: false);

		MapExporter.MapExportResult exported = MapExporter.Export(temp.File("with.map"), withFeatures, options);
		MapExporter.MapExportResult baseline = MapExporter.Export(temp.File("without.map"), withoutFeatures, options);

		// One road brush plus its two raised sidewalks, one trunk plus one crown per tree,
		// and one forest ground patch.
		int treeCount = withFeatures.Vegetation.Count(veg => veg.Type == VegetationType.Tree);
		Assert.True(treeCount > 1);
		// A tree that lands outside the map shell sits inside the sky slab and is dropped as hidden,
		// so the shape count before that drop is what the layout predicts.
		Assert.Equal(
			baseline.Brushes + 1 + 2 + (treeCount * RealisticDimensions.TreeBrushCount) + 1,
			exported.Brushes + exported.HiddenBrushesRemoved);
		Assert.True(exported.PlaneDefinitions > baseline.PlaneDefinitions);
		string map = File.ReadAllText(temp.File("with.map"));
		Assert.Contains("\"classname\" \"worldspawn\"", map);
		Assert.Equal(exported.Brushes, MapExporter.CountSledgeSolids(temp.File("with.map")));

		// Every top-level block after worldspawn must be an entity; bare road/vegetation brushes
		// outside worldspawn make the CSG parser fail with an incomplete entity string error.
		List<string> topLevelBlocks = TopLevelMapBlocks(map);
		Assert.True(topLevelBlocks.Count >= 3);
		Assert.Contains("\"classname\" \"worldspawn\"", topLevelBlocks[0]);
		for (int i = 1; i < topLevelBlocks.Count; i++)
			Assert.Contains("\"classname\"", topLevelBlocks[i]);
	}

	[Fact]
	public void MapExporter_MergesNearCollinearRoadNodesIntoOneBrush()
	{
		// Every centreline segment used to become its own brush (6 planes). A road whose
		// intermediate nodes miss the chord by about 0.2 m now exports as one long brush.
		const string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
				<bounds minlat="0" maxlat="0.001" minlon="0" maxlon="0.001"/>
				<node id="1" lat="0.000100" lon="0.0001"/>
				<node id="2" lat="0.000102" lon="0.0002"/>
				<node id="3" lat="0.000100" lon="0.0003"/>
				<node id="4" lat="0.000102" lon="0.0004"/>
				<node id="5" lat="0.000100" lon="0.0005"/>
				<way id="20">
					<nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="5"/>
					<tag k="highway" v="residential"/><tag k="width" v="6"/>
				</way>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		using var temp = new TempDirectory();
		var options = new MapOptions { Target = MapTarget.Hl1, Wad = "halflife.wad" };
		MapLayout withRoad = MapLayout.Build(map, projection);
		MapLayout withoutRoad = MapLayout.Build(map, projection, importRoads: false);

		MapExporter.MapExportResult exported = MapExporter.Export(temp.File("road.map"), withRoad, options);
		MapExporter.MapExportResult baseline = MapExporter.Export(temp.File("noroad.map"), withoutRoad, options);

		Assert.Equal(4, Assert.Single(withRoad.Roads).Centerline.Length - 1);
		// A residential road gets two raised kerbside sidewalks (6 planes each) beside the road.
		Assert.Equal(baseline.Brushes + 3, exported.Brushes);
		Assert.Equal(baseline.PlaneDefinitions + 18, exported.PlaneDefinitions);
	}

	[Theory]
	[InlineData("", 2)]
	[InlineData("both", 2)]
	[InlineData("left", 1)]
	[InlineData("right", 1)]
	[InlineData("no", 0)]
	[InlineData("separate", 0)]
	public void SidewalkTagControlsRaisedSidewalkBrushes(string sidewalk, int expectedSidewalks)
	{
		string xml = $"""
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
				<bounds minlat="0" maxlat="0.001" minlon="0" maxlon="0.001"/>
				<node id="1" lat="0.000100" lon="0.0001"/>
				<node id="2" lat="0.000100" lon="0.0005"/>
				<way id="20">
					<nd ref="1"/><nd ref="2"/>
					<tag k="highway" v="residential"/><tag k="width" v="6"/><tag k="sidewalk" v="{sidewalk}"/>
				</way>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		using var temp = new TempDirectory();
		var options = new MapOptions { Target = MapTarget.Hl1, Wad = "halflife.wad" };
		MapLayout withRoad = MapLayout.Build(map, projection);
		MapLayout withoutRoad = MapLayout.Build(map, projection, importRoads: false);

		MapExporter.MapExportResult exported = MapExporter.Export(temp.File("road.map"), withRoad, options);
		MapExporter.MapExportResult baseline = MapExporter.Export(temp.File("noroad.map"), withoutRoad, options);

		Assert.Equal(baseline.Brushes + 1 + expectedSidewalks, exported.Brushes);
		Assert.Equal(baseline.PlaneDefinitions + 6 + (expectedSidewalks * 6), exported.PlaneDefinitions);
	}

	[Fact]
	public void RoadLayerAndStructureTags_OffsetRoadGeometryVertically()
	{
		const string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
				<bounds minlat="0" maxlat="0.001" minlon="0" maxlon="0.001"/>
				<node id="1" lat="0.0001" lon="0.0001"/>
				<node id="2" lat="0.0001" lon="0.0005"/>
				<node id="3" lat="0.0003" lon="0.0001"/>
				<node id="4" lat="0.0003" lon="0.0005"/>
				<node id="5" lat="0.0005" lon="0.0001"/>
				<node id="6" lat="0.0005" lon="0.0005"/>
				<way id="20">
					<nd ref="1"/><nd ref="2"/>
					<tag k="highway" v="residential"/><tag k="width" v="6"/><tag k="bridge" v="yes"/><tag k="layer" v="1"/>
				</way>
				<way id="21">
					<nd ref="3"/><nd ref="4"/>
					<tag k="highway" v="residential"/><tag k="width" v="6"/><tag k="layer" v="2"/>
				</way>
				<way id="22">
					<nd ref="5"/><nd ref="6"/>
					<tag k="highway" v="residential"/><tag k="width" v="6"/><tag k="tunnel" v="yes"/><tag k="layer" v="-1"/>
				</way>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		Assert.Equal(3, map.Roads.Count);
		Assert.Contains(map.Roads, road => road.IsTunnel);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection);
		using var temp = new TempDirectory();
		string path = temp.File("layered-roads.map");
		MapExporter.Export(path, layout, new MapOptions { Target = MapTarget.Hl1, Wad = "halflife.wad" });
		string mapText = File.ReadAllText(path);

		double expectedBridgeTop = RealisticDimensions.RoadSurfaceHeightMeters
			+ 2 * RealisticDimensions.RoadVerticalOffsetPerLayerMeters;
		Assert.Equal(expectedBridgeTop,
			HighestFaceZ(mapText, "OUT_PAVE2") / MapOptions.GoldSrcUnitsPerMeter, precision: 3);
		double tunnelTop = LowestFaceZ(mapText, "OUT_PAVE2") / MapOptions.GoldSrcUnitsPerMeter;
		Assert.Equal(RealisticDimensions.TunnelRoadSurfaceDepthMeters, tunnelTop, precision: 3);
	}

	[Fact]
	public void SidewalkTopIsHigherThanRoadSurface()
	{
		const string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
				<bounds minlat="0" maxlat="0.001" minlon="0" maxlon="0.001"/>
				<node id="1" lat="0.000100" lon="0.0001"/>
				<node id="2" lat="0.000100" lon="0.0005"/>
				<way id="20">
					<nd ref="1"/><nd ref="2"/>
					<tag k="highway" v="residential"/><tag k="width" v="6"/><tag k="sidewalk" v="both"/>
				</way>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		using var temp = new TempDirectory();
		var options = new MapOptions { Target = MapTarget.Hl1, Wad = "halflife.wad" };
		MapLayout layout = MapLayout.Build(map, projection);
		string path = temp.File("road.map");
		MapExporter.Export(path, layout, options);
		string mapText = File.ReadAllText(path);

		double roadTop = HighestFaceZ(mapText, "OUT_PAVE2");
		double sidewalkTop = HighestFaceZ(mapText, "OUT_PAVE1");

		Assert.True(sidewalkTop > roadTop, $"Expected sidewalk top {sidewalkTop} above road top {roadTop}");
	}

	[Fact]
	public void VmfRoadExportIncludesRaisedSidewalkSolids()
	{
		const string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
				<bounds minlat="0" maxlat="0.001" minlon="0" maxlon="0.001"/>
				<node id="1" lat="0.000100" lon="0.0001"/>
				<node id="2" lat="0.000100" lon="0.0005"/>
				<way id="20">
					<nd ref="1"/><nd ref="2"/>
					<tag k="highway" v="residential"/><tag k="width" v="6"/><tag k="sidewalk" v="both"/>
				</way>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		using var temp = new TempDirectory();
		var options = new MapOptions { Target = MapTarget.Hl1, Wad = "halflife.wad" };
		MapLayout layout = MapLayout.Build(map, projection);

		VmfExporter.VmfExportResult withSidewalks = VmfExporter.Export(temp.File("with.vmf"), layout, options);
		MapLayout withoutRoads = MapLayout.Build(map, projection, importRoads: false);
		VmfExporter.VmfExportResult baseline = VmfExporter.Export(temp.File("without.vmf"), withoutRoads, options);

		// One carriageway slab plus two raised sidewalk slabs.
		Assert.Equal(baseline.Solids + 3, withSidewalks.Solids);
	}

	private static double LowestFaceZ(string mapText, string material)
	{
		double lowest = double.PositiveInfinity;
		foreach (string rawLine in mapText.Split('\n'))
		{
			string line = rawLine.Trim();
			if (!line.Contains(material, StringComparison.Ordinal))
				continue;
			foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(line, @"\(\s*([-0-9.]+)\s+([-0-9.]+)\s+([-0-9.]+)\s*\)"))
			{
				if (double.TryParse(match.Groups[3].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double z))
					lowest = Math.Min(lowest, z);
			}
		}

		return lowest;
	}

	private static double HighestFaceZ(string mapText, string material)
	{
		double highest = double.NegativeInfinity;
		foreach (string rawLine in mapText.Split('\n'))
		{
			string line = rawLine.Trim();
			if (!line.Contains(material, StringComparison.Ordinal))
				continue;
			foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(line, @"\(\s*([-0-9.]+)\s+([-0-9.]+)\s+([-0-9.]+)\s*\)"))
			{
				if (double.TryParse(match.Groups[3].Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double z))
					highest = Math.Max(highest, z);
			}
		}

		return highest;
	}

	private static List<string> TopLevelMapBlocks(string map)
	{
		var blocks = new List<string>();
		int depth = 0;
		int start = -1;
		for (int i = 0; i < map.Length; i++)
		{
			if (map[i] == '{')
			{
				if (depth == 0)
					start = i;
				depth++;
			}
			else if (map[i] == '}')
			{
				depth--;
				if (depth == 0 && start >= 0)
				{
					blocks.Add(map[start..(i + 1)]);
					start = -1;
				}
			}
		}

		return blocks;
	}

	[Fact]
	public void VmfExporter_WritesRoadsTreeEntitiesAndForestPatches()
	{
		using var temp = new TempDirectory();
		var options = new MapOptions { Target = MapTarget.Hl2 };
		(_, MapLayout withFeatures) = BuildLayout();
		(_, MapLayout withoutFeatures) = BuildLayout(importRoads: false, importVegetation: false);

		VmfExporter.VmfExportResult exported = VmfExporter.Export(temp.File("with.vmf"), withFeatures, options);
		VmfExporter.VmfExportResult baseline = VmfExporter.Export(temp.File("without.vmf"), withoutFeatures, options);

		// The residential road adds its carriageway plus two raised sidewalks, and the forest adds one patch;
		// every tree adds one prop_static entity.
		int treeCount = withFeatures.Vegetation.Count(veg => veg.Type == VegetationType.Tree);
		Assert.True(treeCount > 1);
		Assert.Equal(baseline.Solids + 4, exported.Solids);
		Assert.Equal(baseline.Entities + treeCount, exported.Entities);
		string vmf = File.ReadAllText(temp.File("with.vmf"));
		Assert.Contains("\"classname\" \"prop_static\"", vmf);
		Assert.Contains("\"model\" \"models/props_foliage/tree_deciduous_01a.mdl\"", vmf);
	}
}
