using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class RegionTests
{
	private static LoadedMap Load(TempDirectory temp, IEnumerable<(double Lat, double Lon, double Size, double Height)> buildings)
	{
		string input = temp.File("city.osm");
		File.WriteAllText(input, TestHelpers.OsmWithBuildings(buildings));
		return new ConversionService().Load(input);
	}

	private static (double Lat, double Lon, double Size, double Height)[] Grid(int rows, int columns)
	{
		var buildings = new (double, double, double, double)[rows * columns];
		int index = 0;
		for (int row = 0; row < rows; row++)
		{
			for (int column = 0; column < columns; column++)
				buildings[index++] = (0.001 * (row + 1), 0.001 * (column + 1), 0.0002, 10);
		}

		return buildings;
	}

	[Fact]
	public void Analyze_WithBounds_CropsBuildingsAndRecentersTheRegion()
	{
		using var temp = new TempDirectory();
		LoadedMap map = Load(temp, [
			(0.001, 0.001, 0.0002, 10),
			(0.001, 0.005, 0.0002, 10)
		]);

		var region = new GeoBounds(0.0008, 0.0012, 0.0008, 0.0012);
		ConversionAnalysis cropped = new ConversionService().Analyze(map, new MapOptions
		{
			Target = MapTarget.Hl1,
			Bounds = region
		});

		Assert.False(cropped.HasErrors);
		Assert.Single(cropped.Preview.Buildings);
		Assert.True(Math.Abs(cropped.Preview.Shell.OuterMaxX) < 1000);
		Assert.True(Math.Abs(cropped.Preview.Shell.OuterMinX) < 1000);

		ConversionAnalysis whole = new ConversionService().Analyze(map, new MapOptions { Target = MapTarget.Hl1 });
		Assert.Equal(2, whole.Preview.Buildings.Count);
		Assert.True(Math.Abs(whole.Preview.Shell.OuterMaxX) > 5000);
	}

	[Fact]
	public void Analyze_WithoutExplicitBounds_ClipsWaysToOsmExtract()
	{
		using var temp = new TempDirectory();
		string input = temp.File("extract.osm");
		File.WriteAllText(input, """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6">
			  <bounds minlat="0" minlon="0" maxlat="0.001" maxlon="0.001"/>
			  <node id="1" lat="0.0005" lon="0.0001"/>
			  <node id="2" lat="0.0005" lon="0.0005"/>
			  <node id="3" lat="0.0005" lon="0.05"/>
			  <node id="4" lat="0.0001" lon="0.0001"/>
			  <node id="5" lat="0.0001" lon="0.0002"/>
			  <node id="6" lat="0.0002" lon="0.0002"/>
			  <node id="7" lat="0.0002" lon="0.0001"/>
			  <way id="10">
			    <nd ref="1"/><nd ref="2"/><nd ref="3"/>
			    <tag k="highway" v="residential"/>
			  </way>
			  <way id="11">
			    <nd ref="4"/><nd ref="5"/><nd ref="6"/><nd ref="7"/><nd ref="4"/>
			    <tag k="building" v="yes"/><tag k="height" v="5"/>
			  </way>
			</osm>
			""");
		LoadedMap map = new ConversionService().Load(input);

		ConversionAnalysis analysis = new ConversionService().Analyze(map, new MapOptions { Target = MapTarget.Hl1 });

		Assert.False(analysis.HasErrors);
		Assert.Single(analysis.Preview.Roads);
		// The way runs to lon 0.05, far beyond the 0.001 extract; it must be clipped before export.
		Assert.True(analysis.Preview.Shell.OuterMaxX < 3000, $"Shell extended to {analysis.Preview.Shell.OuterMaxX}.");
	}

	[Fact]
	public void TilePlanner_SplitsUntilEveryTileMeetsTheFaceBudget()
	{
		using var temp = new TempDirectory();
		LoadedMap map = Load(temp, Grid(4, 4));
		var options = new MapOptions { Target = MapTarget.Hl1 };

		MapTilePlan plan = TilePlanner.Plan(map.Map, options, faceBudget: 50);

		Assert.Equal(8, plan.Tiles.Count);
		Assert.Equal(16, plan.Tiles.Sum(tile => tile.BuildingCount));
		Assert.All(plan.Tiles, tile =>
		{
			Assert.Equal(2, tile.BuildingCount);
			Assert.Equal(48, tile.EstimatedFaceDefinitions);
			Assert.False(tile.ExceedsBudget);
		});
		Assert.Empty(plan.OverBudgetTiles);
		Assert.Equal(plan.Region, new GeoBounds(
			plan.Tiles.Min(tile => tile.Bounds.MinLat),
			plan.Tiles.Max(tile => tile.Bounds.MaxLat),
			plan.Tiles.Min(tile => tile.Bounds.MinLon),
			plan.Tiles.Max(tile => tile.Bounds.MaxLon)));
	}

	[Fact]
	public void TilePlanner_FlagsSingleBuildingsThatCannotMeetTheBudget()
	{
		using var temp = new TempDirectory();
		LoadedMap map = Load(temp, [(0.001, 0.001, 0.0002, 10)]);

		MapTilePlan plan = TilePlanner.Plan(map.Map, new MapOptions(), faceBudget: 37);

		MapTile tile = Assert.Single(plan.Tiles);
		Assert.True(tile.ExceedsBudget);
		Assert.Equal(42, tile.EstimatedFaceDefinitions);
		Assert.Same(tile, Assert.Single(plan.OverBudgetTiles));
	}

	[Fact]
	public void TilePlanner_RejectsBudgetsThatOnlyCoverTheShell()
	{
		using var temp = new TempDirectory();
		LoadedMap map = Load(temp, [(0.001, 0.001, 0.0002, 10)]);

		Assert.Throws<ArgumentOutOfRangeException>(() => TilePlanner.Plan(map.Map, new MapOptions(), 36));
	}

	[Fact]
	public void CampaignPlanner_PairsEverySharedTileEdgeAndMapExporterWritesBothEntities()
	{
		using var temp = new TempDirectory();
		LoadedMap map = Load(temp, [
			(0.001, 0.001, 0.0002, 10),
			(0.001, 0.004, 0.0002, 10)
		]);
		var options = new MapOptions { Target = MapTarget.Hl1 };
		MapTilePlan tilePlan = TilePlanner.Plan(map.Map, options, faceBudget: 42);
		Assert.Equal(2, tilePlan.Tiles.Count);

		IReadOnlyDictionary<string, IReadOnlyList<CampaignGate>> campaign =
			CampaignPlanner.Plan(map.Map, tilePlan, options, "city");

		MapTile west = tilePlan.Tiles[0];
		MapTile east = tilePlan.Tiles[1];
		CampaignGate westGate = Assert.Single(campaign[west.Name]);
		CampaignGate eastGate = Assert.Single(campaign[east.Name]);
		Assert.Equal(westGate.LandmarkName, eastGate.LandmarkName);
		Assert.Equal($"city_{east.Name}", westGate.TargetMap);
		Assert.Equal($"city_{west.Name}", eastGate.TargetMap);

		MapOptions westOptions = options.WithBounds(west.Bounds);
		westOptions.CampaignGates = campaign[west.Name];
		string westPath = temp.File("city_tile_001.map");
		MapExporter.MapExportResult result = MapExporter.Export(westPath, BuildLayout(map, west), westOptions);

		Assert.Equal(4, result.Entities);
		Assert.Equal(8, result.Brushes);
		Assert.Equal(48, result.PlaneDefinitions);
		string text = File.ReadAllText(westPath);
		Assert.Contains("\"classname\" \"trigger_changelevel\"", text);
		Assert.Contains("\"model\" \"*1\"", text);
		Assert.Contains($"\"map\" \"city_{east.Name}\"", text);
		Assert.Contains($"\"landmark\" \"{westGate.LandmarkName}\"", text);
		Assert.Contains("\"classname\" \"info_landmark\"", text);
		Assert.Contains($"\"targetname\" \"{eastGate.LandmarkName}\"", text);
	}

	[Fact]
	public void CampaignPlanner_RejectsRotatedMaps()
	{
		using var temp = new TempDirectory();
		LoadedMap map = Load(temp, [(0.001, 0.001, 0.0002, 10)]);
		var options = new MapOptions { Target = MapTarget.Hl1, RotationDegrees = 15 };
		MapTilePlan tilePlan = TilePlanner.Plan(map.Map, options, faceBudget: 42);

		Assert.Throws<ArgumentException>(() => CampaignPlanner.Plan(map.Map, tilePlan, options, "city"));
	}

	private static MapLayout BuildLayout(LoadedMap map, MapTile tile)
	{
		var projection = new MapProjection(tile.Bounds.CenterLat, tile.Bounds.CenterLon, 0);
		return MapLayout.Build(map.Map, projection, tile.Bounds);
	}
}
