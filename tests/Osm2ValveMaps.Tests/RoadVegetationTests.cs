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
		Assert.Equal(2, included.Vegetation.Count);

		Assert.Empty(excluded.Roads);
		Assert.Empty(excluded.Vegetation);
		Assert.Single(excluded.Buildings);

		Assert.Single(roadsOnly.Roads);
		Assert.Empty(roadsOnly.Vegetation);
		Assert.Empty(vegetationOnly.Roads);
		Assert.Equal(2, vegetationOnly.Vegetation.Count);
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

		// One road brush, two tree brushes and one forest patch.
		Assert.Equal(baseline.Brushes + 4, exported.Brushes);
		Assert.True(exported.PlaneDefinitions > baseline.PlaneDefinitions);
		string map = File.ReadAllText(temp.File("with.map"));
		Assert.Contains("\"classname\" \"worldspawn\"", map);

		// Every top-level block after worldspawn must be an entity; bare road/vegetation brushes
		// outside worldspawn make the CSG parser fail with an incomplete entity string error.
		List<string> topLevelBlocks = TopLevelMapBlocks(map);
		Assert.True(topLevelBlocks.Count >= 3);
		Assert.Contains("\"classname\" \"worldspawn\"", topLevelBlocks[0]);
		for (int i = 1; i < topLevelBlocks.Count; i++)
			Assert.Contains("\"classname\"", topLevelBlocks[i]);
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

		// Road and forest add one solid each; the tree adds one prop_static entity.
		Assert.Equal(baseline.Solids + 2, exported.Solids);
		Assert.Equal(baseline.Entities + 1, exported.Entities);
		string vmf = File.ReadAllText(temp.File("with.vmf"));
		Assert.Contains("\"classname\" \"prop_static\"", vmf);
		Assert.Contains("\"model\" \"models/props_foliage/tree_deciduous_01a.mdl\"", vmf);
	}
}
