using Osm2ValveMaps.Core;
using Osm2ValveMaps.Gui.Services;
using Osm2ValveMaps.Gui.ViewModels;

namespace Osm2ValveMaps.Tests;

/// <summary>Tests for the import layers: parsing, layout filtering, exporters, CLI and GUI toggles.</summary>
public class LayerImportTests
{
	private const string LayeredOsm = """
		<?xml version="1.0" encoding="UTF-8"?>
		<osm version="0.6">
		  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
		  <node id="1" lat="0.0001" lon="0.0001"/>
		  <node id="2" lat="0.0001" lon="0.0002"/>
		  <node id="3" lat="0.0002" lon="0.0002"/>
		  <node id="4" lat="0.0002" lon="0.0001"/>
		  <node id="11" lat="0.0003" lon="0.0003"/>
		  <node id="12" lat="0.0003" lon="0.0004"/>
		  <node id="13" lat="0.0004" lon="0.0004"/>
		  <node id="14" lat="0.0004" lon="0.0003"/>
		  <node id="21" lat="0.0005" lon="0.0005"/>
		  <node id="22" lat="0.0005" lon="0.0006"/>
		  <node id="23" lat="0.0006" lon="0.0006"/>
		  <node id="50" lat="0.00025" lon="0.0007"><tag k="highway" v="traffic_signals"/></node>
		  <node id="51" lat="0.0008" lon="0.0002"><tag k="railway" v="tram_stop"/></node>
		  <node id="52" lat="0.0008" lon="0.0003"><tag k="barrier" v="gate"/></node>
		  <node id="53" lat="0.00085" lon="0.0008"><tag k="amenity" v="cafe"/></node>
		  <way id="10">
		    <nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/>
		    <tag k="building" v="yes"/><tag k="height" v="9"/>
		  </way>
		  <way id="11">
		    <nd ref="11"/><nd ref="12"/><nd ref="13"/><nd ref="14"/><nd ref="11"/>
		    <tag k="natural" v="water"/><tag k="water" v="lake"/><tag k="name" v="Pond"/>
		  </way>
		  <way id="12">
		    <nd ref="11"/><nd ref="12"/><nd ref="13"/><nd ref="14"/><nd ref="11"/>
		    <tag k="landuse" v="residential"/>
		  </way>
		  <way id="13">
		    <nd ref="21"/><nd ref="22"/><nd ref="23"/>
		    <tag k="waterway" v="river"/>
		  </way>
		  <way id="14">
		    <nd ref="21"/><nd ref="22"/>
		    <tag k="railway" v="tram"/><tag k="gauge" v="1524"/><tag k="electrified" v="contact_line"/>
		  </way>
		  <way id="15">
		    <nd ref="21"/><nd ref="22"/>
		    <tag k="barrier" v="wall"/><tag k="height" v="2.5"/>
		  </way>
		  <way id="16">
		    <nd ref="22"/><nd ref="23"/>
		    <tag k="power" v="line"/><tag k="voltage" v="110000"/>
		  </way>
		  <way id="17">
		    <nd ref="21"/><nd ref="22"/>
		    <tag k="highway" v="residential"/><tag k="name" v="Main Street"/><tag k="width" v="6"/><tag k="lanes" v="2"/>
		  </way>
		  <way id="18">
		    <nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/>
		    <tag k="indoor" v="corridor"/><tag k="level" v="0"/>
		  </way>
		  <way id="19">
		    <nd ref="21"/><nd ref="23"/>
		    <tag k="boundary" v="administrative"/><tag k="admin_level" v="8"/><tag k="name" v="District"/>
		  </way>
		  <relation id="300">
		    <member type="way" ref="17" role=""/>
		    <tag k="type" v="route"/><tag k="route" v="bus"/><tag k="ref" v="7"/><tag k="name" v="Bus 7"/>
		  </relation>
		  <relation id="301">
		    <member type="way" ref="17" role="from"/>
		    <member type="node" ref="21" role="via"/>
		    <member type="way" ref="17" role="to"/>
		    <tag k="type" v="restriction"/><tag k="restriction" v="no_u_turn"/>
		  </relation>
		</osm>
		""";

	private static (OsmMap Map, MapLayout Layout) Build(OsmLayerSet? layers = null)
	{
		OsmMap map = OsmReader.LoadXml(LayeredOsm);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		MapLayout layout = MapLayout.Build(map, projection, regionBounds: null, importRoads: true, importVegetation: true, layers: layers);
		return (map, layout);
	}

	[Fact]
	public void Analyze_LayerChange_DoesNotReuseCachedLayout()
	{
		using var temp = new TempDirectory();
		string input = temp.File("layered.osm");
		File.WriteAllText(input, LayeredOsm);
		var service = new ConversionService();
		LoadedMap map = service.Load(input);

		ConversionAnalysis all = service.Analyze(map, new MapOptions());
		Assert.Single(all.Preview.Roads);

		OsmLayerSet noRoads = OsmLayerSet.All.With(OsmLayer.Roads, false);
		ConversionAnalysis filtered = service.Analyze(map, new MapOptions { Layers = noRoads });
		Assert.Empty(filtered.Preview.Roads);
	}

	[Fact]
	public void PointDirection_UsesCompassOrNearestWayTangent()
	{
		var empty = new MapLayout([], [], [], [], 0, 0, 0);
		var compassPoint = new PlacedPoint(
			new OsmPointFeature(1, 1, OsmPointKind.StopSign, OsmLayer.Nodes, null, "N"),
			new Vec3(0, 0, 0));
		double? north = MapExporter.ResolvePointDirection(compassPoint, empty);
		Assert.NotNull(north);
		Assert.Equal(Math.PI * 0.5, north.Value, 9);

		var road = new PlacedRoad(
			new OsmRoad(2, [1, 2], "residential", null, null, false, false, 6, null, false, null),
			[new Vec3(-10, 0, 0), new Vec3(10, 0, 0)],
			6);
		var layout = new MapLayout([], [road], [], [], 0, 0, 0);
		var nearbyPoint = new PlacedPoint(
			new OsmPointFeature(3, 3, OsmPointKind.StopSign, OsmLayer.Nodes, null, null),
			new Vec3(0, 0, 5));
		double? east = MapExporter.ResolvePointDirection(nearbyPoint, layout);
		Assert.NotNull(east);
		Assert.Equal(0, east.Value, 9);

		var farPoint = new PlacedPoint(
			new OsmPointFeature(4, 4, OsmPointKind.StopSign, OsmLayer.Nodes, null, null),
			new Vec3(0, 0, 100));
		Assert.Null(MapExporter.ResolvePointDirection(farPoint, layout));
	}

	[Fact]
	public void LayerNames_ParseSets()
	{
		Assert.True(OsmLayers.TryParse("water bodies", out OsmLayer water));
		Assert.Equal(OsmLayer.WaterBodies, water);
		Assert.True(OsmLayers.TryParse("water_bodies", out OsmLayer water2));
		Assert.Equal(OsmLayer.WaterBodies, water2);
		Assert.False(OsmLayers.TryParse("bogosity", out _));

		Assert.True(OsmLayers.TryParseSet("all", out OsmLayerSet all));
		Assert.Equal(OsmLayerSet.All, all);
		Assert.True(OsmLayers.TryParseSet("none", out OsmLayerSet none));
		Assert.Equal(OsmLayerSet.None, none);

		Assert.True(OsmLayers.TryParseSet("roads,water-bodies", out OsmLayerSet two));
		Assert.True(two.Contains(OsmLayer.Roads));
		Assert.True(two.Contains(OsmLayer.WaterBodies));
		Assert.False(two.Contains(OsmLayer.Trees));

		Assert.True(OsmLayers.TryParseSet("-grass", out OsmLayerSet minus));
		Assert.False(minus.Contains(OsmLayer.Grass));
		Assert.True(minus.Contains(OsmLayer.Roads));

		Assert.True(OsmLayers.TryParseSet("+trees", out OsmLayerSet plus));
		Assert.True(plus.Contains(OsmLayer.Trees));
		Assert.False(plus.Contains(OsmLayer.Roads));

		Assert.False(OsmLayers.TryParseSet("roads,bogus", out _));
		Assert.False(OsmLayers.TryParseSet("", out _));
		Assert.False(OsmLayers.TryParseSet(null, out _));

		// Machine names are unique and round-trip through TryParse.
		var names = OsmLayers.AllInOrder.Select(OsmLayers.MachineName).ToArray();
		Assert.Equal(names.Length, names.Distinct(StringComparer.Ordinal).Count());
		// Machine names stay lowercase and stable for scripts and the CLI.
		Assert.Equal(
			new[]
			{
				"roads", "water-bodies", "landuse", "trees", "vegetation", "amenities", "power-lines",
				"boundaries", "addresses", "indoor-mapping", "relations", "nodes", "grass"
			},
			OsmLayers.AllInOrder.Select(OsmLayers.MachineName));
		foreach (OsmLayer layer in OsmLayers.AllInOrder)
		{
			Assert.True(OsmLayers.TryParse(OsmLayers.MachineName(layer), out OsmLayer parsed));
			Assert.Equal(layer, parsed);
			Assert.True(OsmLayers.TryParse(OsmLayers.DisplayName(layer), out OsmLayer byDisplay));
			Assert.Equal(layer, byDisplay);
			Assert.False(string.IsNullOrWhiteSpace(OsmLayers.DisplayName(layer)));
			Assert.False(string.IsNullOrWhiteSpace(OsmLayers.Description(layer)));
			Assert.EndsWith(".", OsmLayers.Description(layer));
		}
	}

	[Fact]
	public void Reader_LoadsLayerFeatures()
	{
		OsmMap map = OsmReader.LoadXml(LayeredOsm);

		Assert.Single(map.Buildings);

		Assert.Equal(2, map.WaterBodies.Count);
		OsmWaterBody pond = Assert.Single(map.WaterBodies, item => !item.IsLinear);
		Assert.Equal("Pond", pond.Name);
		Assert.Equal(4, pond.NodeIds.Length);
		OsmWaterBody river = Assert.Single(map.WaterBodies, item => item.IsLinear);
		Assert.Equal("river", river.WaterType);
		Assert.Equal(12.0, river.WidthMeters);

		OsmLandusePolygon landuse = Assert.Single(map.LandusePolygons);
		Assert.Equal("residential", landuse.Landuse);

		OsmRailway tram = Assert.Single(map.Railways);
		Assert.Equal("tram", tram.RailwayType);
		Assert.Equal(1.524, tram.GaugeMeters ?? 0);
		Assert.True(tram.Electrified);

		OsmBarrier wall = Assert.Single(map.Barriers);
		Assert.Equal("wall", wall.BarrierType);
		Assert.Equal(2.5, wall.HeightMeters ?? 0);

		OsmPowerLine line = Assert.Single(map.PowerLines);
		Assert.Equal("line", line.PowerType);
		Assert.Equal(110000.0, line.Voltage ?? 0);

		OsmBoundary boundary = Assert.Single(map.Boundaries);
		Assert.Equal("District", boundary.Name);
		Assert.Equal(8, boundary.AdminLevel);

		Assert.Single(map.IndoorAreas);
		Assert.Empty(map.IndoorPassages);

		Assert.Equal(4, map.PointFeatures.Count);
		Assert.Contains(map.PointFeatures, point => point.Kind == OsmPointKind.TrafficSignals);
		Assert.Contains(map.PointFeatures, point => point.Kind == OsmPointKind.TramStop && point.Layer == OsmLayer.Amenities);
		Assert.Contains(map.PointFeatures, point => point.Kind == OsmPointKind.Gate && point.Layer == OsmLayer.Boundaries);
		Assert.Contains(map.PointFeatures, point => point.Kind == OsmPointKind.Cafe && point.Layer == OsmLayer.Amenities);

		OsmRoute route = Assert.Single(map.Routes);
		Assert.Equal("7", route.Ref);
		Assert.Equal(new long[] { 17 }, route.MemberWayIds);

		OsmRestriction restriction = Assert.Single(map.Restrictions);
		Assert.Equal(21, restriction.ViaNodeId);
		Assert.Equal("no_u_turn", restriction.Restriction);
	}

	[Fact]
	public void Reader_BuildingPassageBecomesIndoorPassageNotRoad()
	{
		string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
			  <node id="1" lat="0" lon="0"/>
			  <node id="2" lat="0" lon="0.0002"/>
			  <way id="5">
			    <nd ref="1"/><nd ref="2"/>
			    <tag k="highway" v="service"/><tag k="tunnel" v="building_passage"/><tag k="width" v="3"/>
			  </way>
			</osm>
			""";

		OsmMap map = OsmReader.LoadXml(xml);

		Assert.Empty(map.Roads);
		OsmIndoorPassage passage = Assert.Single(map.IndoorPassages);
		Assert.Equal(3.0, passage.WidthMeters ?? 0);
	}

	[Fact]
	public void MapLayout_DrawsOneRouteRibbonPerStreetWay()
	{
		// Each direction of a transit line is its own relation in OSM, so one way is often a
		// member of two routes. The ribbon is the same, so only the first route may draw it.
		string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
			  <node id="1" lat="0.0002" lon="0.0002"/>
			  <node id="2" lat="0.0002" lon="0.0006"/>
			  <node id="3" lat="0.0006" lon="0.0006"/>
			  <way id="10"><nd ref="1"/><nd ref="2"/><tag k="highway" v="residential"/></way>
			  <way id="11"><nd ref="2"/><nd ref="3"/><tag k="highway" v="residential"/></way>
			  <relation id="100">
			    <member type="way" ref="10" role=""/><member type="way" ref="11" role=""/>
			    <tag k="type" v="route"/><tag k="route" v="tram"/><tag k="ref" v="28"/>
			  </relation>
			  <relation id="101">
			    <member type="way" ref="10" role=""/>
			    <tag k="type" v="route"/><tag k="route" v="tram"/><tag k="ref" v="28"/>
			  </relation>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);

		MapLayout layout = MapLayout.Build(map, projection);

		Assert.Equal(2, map.Routes.Count);
		PlacedRoute route = Assert.Single(layout.Routes);
		Assert.Equal(2, route.Segments.Count); // way 10 once and way 11 once, not three ribbons
	}

	[Fact]
	public void MapLayout_LayerSelectionFiltersFeatures()
	{
		(_, MapLayout all) = Build();
		Assert.Single(all.Buildings);
		Assert.Single(all.Roads);
		Assert.Equal(2, all.WaterBodies.Count);
		Assert.Single(all.Landuse);
		Assert.Single(all.Railways);
		Assert.Single(all.Barriers);
		Assert.Single(all.PowerLines);
		Assert.Single(all.Boundaries);
		Assert.Equal(4, all.Points.Count);
		Assert.Single(all.Routes);
		Assert.Single(all.Restrictions);
		Assert.Single(all.IndoorAreas);

		(_, MapLayout none) = Build(OsmLayerSet.None);
		Assert.Single(none.Buildings);
		Assert.Empty(none.Roads);
		Assert.Empty(none.WaterBodies);
		Assert.Empty(none.Landuse);
		Assert.Empty(none.Railways);
		Assert.Empty(none.Barriers);
		Assert.Empty(none.PowerLines);
		Assert.Empty(none.Boundaries);
		Assert.Empty(none.Points);
		Assert.Empty(none.Routes);
		Assert.Empty(none.Restrictions);
		Assert.Empty(none.IndoorAreas);

		OsmLayerSet roadsOnly = OsmLayerSet.None.With(OsmLayer.Roads, true);
		(_, MapLayout roadsLayout) = Build(roadsOnly);
		Assert.Single(roadsLayout.Roads);
		Assert.Empty(roadsLayout.WaterBodies);
		// Railways/tram tracks are part of the roads layer (there is no separate rail layer).
		Assert.Single(roadsLayout.Railways);
		Assert.Empty(roadsLayout.Points);
	}

	[Fact]
	public void GrassLayer_AloneImportsGrassAndMeadow()
	{
		const string xml = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
			  <node id="1" lat="0.0001" lon="0.0001"/>
			  <node id="2" lat="0.0001" lon="0.0002"/>
			  <node id="3" lat="0.0002" lon="0.0002"/>
			  <node id="4" lat="0.0002" lon="0.0001"/>
			  <node id="5" lat="0.0003" lon="0.0003"/>
			  <node id="6" lat="0.0003" lon="0.0004"/>
			  <node id="7" lat="0.0004" lon="0.0004"/>
			  <node id="8" lat="0.0004" lon="0.0003"/>
			  <node id="9" lat="0.0005" lon="0.0005"/>
			  <node id="10" lat="0.0005" lon="0.0006"/>
			  <node id="11" lat="0.0006" lon="0.0006"/>
			  <node id="12" lat="0.0006" lon="0.0005"/>
			  <way id="10">
			    <nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/>
			    <tag k="landuse" v="grass"/>
			  </way>
			  <way id="11">
			    <nd ref="5"/><nd ref="6"/><nd ref="7"/><nd ref="8"/><nd ref="5"/>
			    <tag k="landuse" v="meadow"/>
			  </way>
			  <way id="12">
			    <nd ref="9"/><nd ref="10"/><nd ref="11"/><nd ref="12"/><nd ref="9"/>
			    <tag k="landuse" v="forest"/>
			  </way>
			</osm>
			""";
		OsmMap map = OsmReader.LoadXml(xml);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);

		MapLayout grassOnly = MapLayout.Build(map, projection, layers: OsmLayerSet.None.With(OsmLayer.Grass, true));
		Assert.Equal(2, grassOnly.Vegetation.Count);
		Assert.All(grassOnly.Vegetation, veg => Assert.True(veg.Type is VegetationType.Grass or VegetationType.Meadow));
		Assert.All(grassOnly.Vegetation, veg => Assert.NotNull(veg.Footprint));

		MapLayout vegetationOnly = MapLayout.Build(map, projection, layers: OsmLayerSet.None.With(OsmLayer.Vegetation, true));
		Assert.DoesNotContain(vegetationOnly.Vegetation, veg => veg.Type is VegetationType.Grass or VegetationType.Meadow);
		Assert.Contains(vegetationOnly.Vegetation, veg => veg.Type == VegetationType.Forest && veg.Footprint != null);

		// The legacy import switch still disables the grass layer with default layers.
		MapLayout legacyOff = MapLayout.Build(map, projection, importVegetation: false, layers: OsmLayerSet.All);
		Assert.Empty(legacyOff.Vegetation);
	}

	[Fact]
	public void Exporters_IncludeLayerGeometryAndTextures()
	{
		using var temp = new TempDirectory();
		(_, MapLayout layout) = Build();

		string mapPath = temp.File("layers.map");
		var mapOptions = new MapOptions { Target = MapTarget.Hl1 };
		MapExporter.Export(mapPath, layout, mapOptions);
		string mapText = File.ReadAllText(mapPath);
		Assert.Contains(MaterialPalette.DefaultHlWater, mapText);

		string vmfPath = temp.File("layers.vmf");
		VmfExporter.Export(vmfPath, layout, mapOptions.WithTarget(MapTarget.Hl2));
		string vmfText = File.ReadAllText(vmfPath);
		Assert.Contains(MaterialPalette.DefaultVmfWater, vmfText);

		string objPath = temp.File("layers.obj");
		ObjExporter.Export(objPath, layout, mapOptions);
		string objText = File.ReadAllText(objPath);
		Assert.Contains("water_mat", objText);
		Assert.Contains("usemtl", objText);
	}

	[Fact]
	public void Cli_LayersOption()
	{
		using var temp = new TempDirectory();
		string osm = temp.File("layers.osm");
		File.WriteAllText(osm, LayeredOsm);

		(int helpCode, string help, _) = TestHelpers.RunCli("--help");
		Assert.Equal(0, helpCode);
		Assert.Contains("--layers", help);

		(int badCode, _, string badError) = TestHelpers.RunCli(osm, "--layers", "bogus");
		Assert.NotEqual(0, badCode);
		Assert.Contains("Invalid --layers value 'bogus'", badError);

		(int okCode, _, string okError) = TestHelpers.RunCli(osm, "-obj", "-novmf", "--layers", "none");
		Assert.Equal(0, okCode);
		Assert.Equal(string.Empty, okError);
	}

	[Fact]
	public void Gui_LayerTogglesSyncAndPersist()
	{
		var store = new FakeSettingsStore();
		var viewModel = new MainWindowViewModel(
			new ConversionService(), store, new FakeDialogService(), TimeSpan.Zero);

		Assert.Equal(13, viewModel.LayerToggles.Count);
		Assert.All(viewModel.LayerToggles, item => Assert.True(item.IsChecked));
		Assert.Equal(OsmLayerSet.All, viewModel.CurrentLayers());

		// Every layer has a readable name and a short description.
		Assert.Equal("Roads & Railways", viewModel.LayerToggles.Single(item => item.Layer == OsmLayer.Roads).Name);
		Assert.Equal("Road Signs & Crossings", viewModel.LayerToggles.Single(item => item.Layer == OsmLayer.Nodes).Name);
		Assert.Equal(13, viewModel.LayerToggles.Select(item => item.Name).Distinct(StringComparer.Ordinal).Count());
		Assert.All(viewModel.LayerToggles, item =>
		{
			Assert.False(string.IsNullOrWhiteSpace(item.Name));
			Assert.False(string.IsNullOrWhiteSpace(item.Description));
		});
		Assert.Contains("rail", viewModel.LayerToggles.Single(item => item.Layer == OsmLayer.Roads).Description, StringComparison.OrdinalIgnoreCase);

		LayerToggleItem roads = viewModel.LayerToggles.Single(item => item.Layer == OsmLayer.Roads);
		roads.IsChecked = false;
		Assert.False(viewModel.CurrentLayers().Contains(OsmLayer.Roads));
		Assert.Equal(OsmLayerSet.All.With(OsmLayer.Roads, false).Mask, store.Current.LayersMask);
		Assert.False(store.Current.ImportRoads);

		// The saved mask survives a restart.
		var reloaded = new MainWindowViewModel(new ConversionService(), store, new FakeDialogService(), TimeSpan.Zero);
		Assert.False(reloaded.CurrentLayers().Contains(OsmLayer.Roads));
		Assert.True(reloaded.CurrentLayers().Contains(OsmLayer.Amenities));

		roads.IsChecked = true;
		Assert.True(viewModel.CurrentLayers().Contains(OsmLayer.Roads));
		Assert.True(store.Current.ImportRoads);

		viewModel.SelectNoLayersCommand.Execute(null);
		Assert.Equal(OsmLayerSet.None, viewModel.CurrentLayers());
		Assert.False(store.Current.ImportRoads);
		Assert.False(store.Current.ImportVegetation);
		Assert.Equal(OsmLayerSet.None.Mask, store.Current.LayersMask);

		viewModel.SelectAllLayersCommand.Execute(null);
		Assert.Equal(OsmLayerSet.All, viewModel.CurrentLayers());
		Assert.True(store.Current.ImportRoads);
		Assert.True(store.Current.ImportVegetation);
		Assert.Equal(OsmLayerSet.All.Mask, store.Current.LayersMask);
	}

	[Fact]
	public void Gui_LegacyImportSwitchesFoldIntoLayers()
	{
		var store = new FakeSettingsStore(new AppSettings
		{
			LayersMask = OsmLayerSet.AllMask,
			ImportRoads = false,
			ImportVegetation = false
		});
		var viewModel = new MainWindowViewModel(
			new ConversionService(), store, new FakeDialogService(), TimeSpan.Zero);

		OsmLayerSet layers = viewModel.CurrentLayers();
		Assert.False(layers.Contains(OsmLayer.Roads));
		Assert.False(layers.Contains(OsmLayer.Trees));
		Assert.False(layers.Contains(OsmLayer.Vegetation));
		Assert.False(layers.Contains(OsmLayer.Grass));
		Assert.True(layers.Contains(OsmLayer.WaterBodies));

		viewModel.LayerToggles.Single(item => item.Layer == OsmLayer.Roads).IsChecked = true;
		Assert.True(viewModel.CurrentLayers().Contains(OsmLayer.Roads));
		Assert.True(new OsmLayerSet(store.Current.LayersMask).Contains(OsmLayer.Roads));
		Assert.True(store.Current.ImportRoads);
	}
}
