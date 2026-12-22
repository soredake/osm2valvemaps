using System.Text.Json;
using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class TiledCliTests
{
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
	public void Cli_Bounds_CropsBuildingsAndExportsTheRecenteredRegion()
	{
		using var temp = new TempDirectory();
		string input = temp.File("city.osm");
		File.WriteAllText(input, TestHelpers.OsmWithBuildings([
			(0.001, 0.001, 0.0002, 10),
			(0.001, 0.005, 0.0002, 10)
		]));

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(
			input, "-map", "-novmf", "--bounds", "0.0008,0.0008,0.0012,0.0012");

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		Assert.Contains("Buildings: 1", stdout);
		Assert.Contains("map: 7 brushes", stdout);
		Assert.True(File.Exists(temp.File("city.map")));
	}

	[Fact]
	public void Cli_TileAuto_WritesOneMapPerTileAndALinkManifest()
	{
		using var temp = new TempDirectory();
		string input = temp.File("city.osm");
		File.WriteAllText(input, TestHelpers.OsmWithBuildings(Grid(2, 2)));

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(
			input, "-map", "-novmf", "--profile", "hl1", "--tile", "auto", "--tile-max-faces", "50", "--link", "campaign");

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		Assert.Contains("Tiles: 2", stdout);

		string west = temp.File("city_tile_001.map");
		string east = temp.File("city_tile_002.map");
		string manifest = temp.File("city.tiles.json");
		Assert.True(File.Exists(west));
		Assert.True(File.Exists(east));
		Assert.True(File.Exists(manifest));

		string westText = File.ReadAllText(west);
		string eastText = File.ReadAllText(east);
		Assert.Contains("\"classname\" \"trigger_changelevel\"", westText);
		Assert.Contains("\"map\" \"city_tile_002\"", westText);
		Assert.Contains("\"classname\" \"info_landmark\"", westText);
		Assert.Contains("\"classname\" \"trigger_changelevel\"", eastText);
		Assert.Contains("\"map\" \"city_tile_001\"", eastText);

		using JsonDocument document = JsonDocument.Parse(File.ReadAllText(manifest));
		JsonElement root = document.RootElement;
		Assert.True(root.GetProperty("linked").GetBoolean());
		Assert.Equal(50, root.GetProperty("faceBudget").GetInt32());
		JsonElement tiles = root.GetProperty("tiles");
		Assert.Equal(2, tiles.GetArrayLength());
		Assert.Equal("city_tile_001", tiles[0].GetProperty("map").GetString());
		Assert.Equal("city_tile_002", tiles[0].GetProperty("links")[0].GetProperty("map").GetString());
		Assert.Equal("gate_001_002", tiles[1].GetProperty("links")[0].GetProperty("landmark").GetString());
	}

	[Fact]
	public void Cli_TileAuto_ExportsVmfTilesWithoutCampaignLinks()
	{
		using var temp = new TempDirectory();
		string input = temp.File("city.osm");
		File.WriteAllText(input, TestHelpers.OsmWithBuildings(Grid(2, 2)));

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(
			input, "--tile", "auto", "--tile-max-faces", "50");

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		Assert.Contains("Tiles: 2", stdout);
		Assert.True(File.Exists(temp.File("city_tile_001.vmf")));
		Assert.True(File.Exists(temp.File("city_tile_002.vmf")));
		Assert.DoesNotContain("\"classname\" \"trigger_changelevel\"", File.ReadAllText(temp.File("city_tile_001.vmf")));
	}

	[Fact]
	public void Cli_TileAuto_RequiresLinkCampaignToUseMapOutput()
	{
		using var temp = new TempDirectory();
		string input = temp.File("city.osm");
		File.WriteAllText(input, TestHelpers.OsmWithBuildings(Grid(1, 1)));

		(int exitCode, _, string stderr) = TestHelpers.RunCli(input, "-novmf", "--tile", "auto", "--link", "campaign");

		Assert.Equal(1, exitCode);
		Assert.Contains("--link campaign requires -map output.", stderr);
	}

	[Fact]
	public void Cli_TileAuto_RejectsCampaignLinksForSourceProfiles()
	{
		using var temp = new TempDirectory();
		string input = temp.File("city.osm");
		File.WriteAllText(input, TestHelpers.OsmWithBuildings(Grid(1, 1)));

		(int exitCode, _, string stderr) = TestHelpers.RunCli(
			input, "-map", "-novmf", "--profile", "hl2", "--tile", "auto", "--link", "campaign");

		Assert.Equal(1, exitCode);
		Assert.Contains("supports GoldSrc profiles only", stderr);
	}

	[Fact]
	public void Cli_TileMaxFaces_RequiresTileAuto()
	{
		using var temp = new TempDirectory();
		string input = temp.File("city.osm");
		File.WriteAllText(input, TestHelpers.OsmWithBuildings(Grid(1, 1)));

		(int exitCode, _, string stderr) = TestHelpers.RunCli(input, "--tile-max-faces", "100");

		Assert.Equal(1, exitCode);
		Assert.Contains("--tile-max-faces requires --tile auto.", stderr);
	}

	[Fact]
	public void TilePlanner_RespectsAnExplicitBoundsRegion()
	{
		using var temp = new TempDirectory();
		string input = temp.File("city.osm");
		File.WriteAllText(input, TestHelpers.OsmWithBuildings(Grid(3, 3)));
		LoadedMap map = new ConversionService().Load(input);
		var options = new MapOptions
		{
			Target = MapTarget.Hl1,
			Bounds = new GeoBounds(0.0017, 0.0033, 0.0017, 0.0033)
		};

		MapTilePlan plan = TilePlanner.Plan(map.Map, options, faceBudget: 1000);

		MapTile tile = Assert.Single(plan.Tiles);
		Assert.Equal(4, tile.BuildingCount);
		Assert.Equal(options.Bounds, tile.Bounds);
	}
}
