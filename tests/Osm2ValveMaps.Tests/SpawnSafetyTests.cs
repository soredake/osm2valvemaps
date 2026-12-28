using System.Globalization;
using System.Text.RegularExpressions;
using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class SpawnSafetyTests
{
	[Fact]
	public void MapExporter_MovesSpawnOffTreeTrunkAtTheDefaultSpot()
	{
		using var temp = new TempDirectory();
		string path = temp.File("spawn-in-tree.map");
		MapLayout buildings = TestHelpers.SimpleLayout(height: 10);

		// The default spawn is 64 units west and 150 units north of the shell centre,
		// which is local metres (-2.133, -5.0) before scaling.
		var tree = new PlacedVegetation(
			new OsmVegetation(1, new long[] { 1 }, VegetationType.Tree, null, 10, "natural=tree"),
			new Vec3(-64.0 / 30.0, 0, -150.0 / 30.0),
			null,
			VegetationType.Tree);
		var layout = new MapLayout(
			buildings.Buildings,
			Array.Empty<PlacedRoad>(),
			new[] { tree },
			Array.Empty<string>(),
			0,
			0,
			0);

		MapExporter.Export(path, layout, new MapOptions { Target = MapTarget.Hl1 });

		string[] lines = File.ReadAllLines(path);
		Vec3 spawn = SpawnOrigin(lines, "info_player_start");
		Assert.NotEqual(-64.0, Math.Round(spawn.X, 3));
		Assert.False(SpawnSafety.IsBlocked(spawn, MapBrushGeometry.ReadWorldBrushes(lines)));
	}

	[Fact]
	public void MapExporter_LeavesAnUnblockedSpawnAlone()
	{
		using var temp = new TempDirectory();
		string path = temp.File("spawn-clear.map");

		MapExporter.Export(path, TestHelpers.SimpleLayout(height: 10), new MapOptions { Target = MapTarget.Hl1 });

		Vec3 spawn = SpawnOrigin(File.ReadAllLines(path), "info_player_start");
		Assert.Equal(-64.0, Math.Round(spawn.X, 3));
		Assert.Equal(Math.Round(5 * MapOptions.GoldSrcUnitsPerMeter, 3), Math.Round(spawn.Y, 3));
	}

	private static Vec3 SpawnOrigin(string[] lines, string spawnClass)
	{
		int classLine = Array.FindIndex(lines, line => line.Trim() == $"\"classname\" \"{spawnClass}\"");
		Assert.True(classLine >= 0, $"No {spawnClass} entity.");
		int originLine = Array.FindIndex(lines, classLine + 1, line => line.Contains("\"origin\"", StringComparison.Ordinal));
		Assert.True(originLine >= 0, "No spawn origin.");
		Match match = Regex.Match(lines[originLine], "\"origin\" \"([^\"]+)\"");
		Assert.True(match.Success, "Spawn origin has no value.");
		string[] parts = match.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		return new Vec3(
			double.Parse(parts[0], CultureInfo.InvariantCulture),
			double.Parse(parts[1], CultureInfo.InvariantCulture),
			double.Parse(parts[2], CultureInfo.InvariantCulture));
	}
}
