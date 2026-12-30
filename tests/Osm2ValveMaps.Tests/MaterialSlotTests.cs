using Osm2ValveMaps.Core;
using Osm2ValveMaps.Gui.Services;
using Osm2ValveMaps.Gui.ViewModels;

namespace Osm2ValveMaps.Tests;

/// <summary>Tests for the Road material slot, Grass patch wiring, and CLI/GUI exposure of all material slots.</summary>
public class MaterialSlotTests
{
	private const string RoadGrassOsm = """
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
		  <node id="24" lat="0.0006" lon="0.0005"/>
		  <way id="10">
		    <nd ref="1"/><nd ref="2"/><nd ref="3"/><nd ref="4"/><nd ref="1"/>
		    <tag k="building" v="yes"/><tag k="height" v="9"/>
		  </way>
		  <way id="11">
		    <nd ref="21"/><nd ref="22"/>
		    <tag k="highway" v="residential"/><tag k="width" v="6"/>
		  </way>
		  <way id="12">
		    <nd ref="11"/><nd ref="12"/><nd ref="13"/><nd ref="14"/><nd ref="11"/>
		    <tag k="landuse" v="meadow"/>
		  </way>
		  <way id="13">
		    <nd ref="21"/><nd ref="22"/><nd ref="23"/><nd ref="24"/><nd ref="21"/>
		    <tag k="natural" v="water"/>
		  </way>
		</osm>
		""";

	private static MapLayout BuildLayout()
	{
		OsmMap map = OsmReader.LoadXml(RoadGrassOsm);
		var projection = new MapProjection(map.Bounds.CenterLat, map.Bounds.CenterLon, 0);
		return MapLayout.Build(map, projection, regionBounds: null, importRoads: true, importVegetation: true, layers: null);
	}

	[Fact]
	public void Palette_RoadDefaultsAndOverrides()
	{
		MaterialPalette goldSrc = MaterialPalette.ForGoldSrc(null);
		Assert.Equal(MaterialPalette.DefaultHlRoad, goldSrc.Road);
		Assert.Equal(MaterialPalette.DefaultHlGrass, goldSrc.Grass);
		Assert.Contains(goldSrc.Road, goldSrc.All());

		MaterialPalette vmf = MaterialPalette.ForVmf(null);
		Assert.Equal(MaterialPalette.DefaultVmfRoad, vmf.Road);
		Assert.Equal(MaterialPalette.DefaultVmfGrass, vmf.Grass);
		// grassfloor001a has only a .vtf in HL2; guard the valid .vmt default.
		Assert.Equal("nature/grassfloor002a", MaterialPalette.DefaultVmfGrass);
		// asphalt_001a and water/water_grey01 are not shipped with HL2; guard valid defaults.
		Assert.Equal("concrete/concretefloor028c", MaterialPalette.DefaultVmfRoad);
		Assert.Equal("nature/water_canals_water_clear", MaterialPalette.DefaultVmfWater);
		Assert.Contains(vmf.Road, vmf.All());

		var overrides = new MaterialOverrides
		{
			Road = "MYROAD",
			Water = "MYWATER",
			Grass = "MYGRASS",
			RailBed = "MYBED",
			RailSteel = "MYSTEEL",
			Fence = "MYFENCE",
			Route = "MYROUTE"
		};
		MaterialPalette customGold = MaterialPalette.ForGoldSrc(overrides);
		Assert.Equal("MYROAD", customGold.Road);
		Assert.Equal("MYWATER", customGold.Water);
		Assert.Equal("MYGRASS", customGold.Grass);
		Assert.Equal("MYBED", customGold.RailBed);
		Assert.Equal("MYSTEEL", customGold.RailSteel);
		Assert.Equal("MYFENCE", customGold.Fence);
		Assert.Equal("MYROUTE", customGold.Route);

		MaterialPalette customVmf = MaterialPalette.ForVmf(overrides);
		Assert.Equal("MYROAD", customVmf.Road);
		Assert.Equal("MYGRASS", customVmf.Grass);

		Assert.Equal("XROAD", goldSrc.With("Road", "XROAD").Road);
		Assert.Equal("XGRASS", goldSrc.With("Grass", "XGRASS").Grass);
	}

	[Fact]
	public void Exporters_RoadAndGrassUseTheirSlots()
	{
		using var temp = new TempDirectory();
		MapLayout layout = BuildLayout();
		Assert.NotEmpty(layout.Roads);
		Assert.Contains(layout.Vegetation, veg =>
			veg.Footprint != null && veg.Type is VegetationType.Grass or VegetationType.Meadow);

		var mapOptions = new MapOptions { Target = MapTarget.Hl1 };
		string mapPath = temp.File("slots.map");
		MapExporter.Export(mapPath, layout, mapOptions);
		string mapText = File.ReadAllText(mapPath);
		Assert.Contains(MaterialPalette.DefaultHlRoad, mapText);
		Assert.Contains(MaterialPalette.DefaultHlGrass, mapText);

		string vmfPath = temp.File("slots.vmf");
		VmfExporter.Export(vmfPath, layout, mapOptions.WithTarget(MapTarget.Hl2));
		string vmfText = File.ReadAllText(vmfPath);
		Assert.Contains($"\"material\" \"{MaterialPalette.DefaultVmfRoad}\"", vmfText);
		Assert.Contains($"\"material\" \"{MaterialPalette.DefaultVmfGrass}\"", vmfText);
	}

	[Fact]
	public void Exporters_RoadAndGrassOverridesApply()
	{
		using var temp = new TempDirectory();
		MapLayout layout = BuildLayout();
		var mapOptions = new MapOptions
		{
			Target = MapTarget.Hl1,
			Materials = new MaterialOverrides { Road = "MYROAD", Grass = "MYGRASS" }
		};

		string mapPath = temp.File("custom.map");
		MapExporter.Export(mapPath, layout, mapOptions);
		string mapText = File.ReadAllText(mapPath);
		Assert.Contains("MYROAD", mapText);
		Assert.Contains("MYGRASS", mapText);
	}

	[Fact]
	public void Cli_MaterialSlotFlags()
	{
		using var temp = new TempDirectory();
		string osm = temp.File("slots.osm");
		File.WriteAllText(osm, RoadGrassOsm);

		(int helpCode, string help, _) = TestHelpers.RunCli("--help");
		Assert.Equal(0, helpCode);
		foreach (string flag in new[] { "--road", "--water", "--grass", "--rail-bed", "--rail-steel", "--fence", "--route" })
			Assert.Contains(flag, help);

		(int okCode, _, string okError) = TestHelpers.RunCli(
			osm, "-map", "-novmf",
			"--road=MYROAD", "--grass=MYGRASS", "--water=MYWATER",
			"--rail-bed=MYBED", "--rail-steel=MYSTEEL", "--fence=MYFENCE", "--route=MYROUTE");
		Assert.Equal(0, okCode);
		Assert.Equal(string.Empty, okError);
		string map = File.ReadAllText(temp.File("slots.map"));
		Assert.Contains("MYROAD", map);
		Assert.Contains("MYGRASS", map);
		Assert.Contains("MYWATER", map);

		(int badCode, _, string badError) = TestHelpers.RunCli(osm, "-map", "-novmf", "--road", "THIS_NAME_IS_TOO_LONG");
		Assert.Equal(1, badCode);
		Assert.Contains("longer than 15 characters", badError);
	}

	[Fact]
	public void Gui_MaterialSlotsPersist()
	{
		var store = new FakeSettingsStore();
		var viewModel = new MainWindowViewModel(
			new ConversionService(), store, new FakeDialogService(), TimeSpan.Zero);

		viewModel.RoadMaterial = "MYROAD";
		viewModel.WaterMaterial = "MYWATER";
		viewModel.GrassMaterial = "MYGRASS";
		viewModel.RailBedMaterial = "MYBED";
		viewModel.RailSteelMaterial = "MYSTEEL";
		viewModel.FenceMaterial = "MYFENCE";
		viewModel.RouteMaterial = "MYROUTE";

		Assert.Equal("MYROAD", store.Current.Road);
		Assert.Equal("MYWATER", store.Current.Water);
		Assert.Equal("MYGRASS", store.Current.Grass);
		Assert.Equal("MYBED", store.Current.RailBed);
		Assert.Equal("MYSTEEL", store.Current.RailSteel);
		Assert.Equal("MYFENCE", store.Current.Fence);
		Assert.Equal("MYROUTE", store.Current.Route);

		var reloaded = new MainWindowViewModel(
			new ConversionService(), store, new FakeDialogService(), TimeSpan.Zero);
		Assert.Equal("MYROAD", reloaded.RoadMaterial);
		Assert.Equal("MYWATER", reloaded.WaterMaterial);
		Assert.Equal("MYGRASS", reloaded.GrassMaterial);
		Assert.Equal("MYBED", reloaded.RailBedMaterial);
		Assert.Equal("MYSTEEL", reloaded.RailSteelMaterial);
		Assert.Equal("MYFENCE", reloaded.FenceMaterial);
		Assert.Equal("MYROUTE", reloaded.RouteMaterial);
	}
}
