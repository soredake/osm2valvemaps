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

		// The tree sits 120 m west and 150 m north of the building. Its 4 m canopy
		// therefore stays 120 m from the building, clear of the 32 m hull half-width,
		// so the spawn should remain at the shell centre (which shifts with the tree).
		var tree = new PlacedVegetation(
			new OsmVegetation(1, new long[] { 1 }, VegetationType.Tree, null, 10, "natural=tree"),
			new Vec3(-120.0, 0, -150.0),
			null,
			VegetationType.Tree);
		MapLayout layout = new(
			buildings.Buildings,
			Array.Empty<PlacedRoad>(),
			new[] { tree },
			Array.Empty<string>(),
			0,
			0,
			0);
		var options = new MapOptions { Target = MapTarget.Hl1, Scale = 0.65 };
		ShellGeometry shell = ShellGeometry.Compute(layout, options, TargetProfile.Hl1, "test");
		Vec3 expected = shell.SpawnPlanPosition;

		MapExporter.Export(path, layout, options);

		string[] lines = File.ReadAllLines(path);
		Vec3 spawn = SpawnOrigin(lines, "info_player_start");
		IReadOnlyList<MapBrush> brushes = MapBrushGeometry.ReadWorldBrushes(lines);
		Assert.True(brushes.Count > 0, "No brushes.");
		Assert.Equal(Math.Round(expected.X, 3), Math.Round(spawn.X, 3));
		Assert.Equal(Math.Round(expected.Y, 3), Math.Round(spawn.Y, 3));

		// The tree canopy is 4 m wide around (-120, -150) and the shell centre is
		// 60 m east / 75 m south of it, so the centre is free. Any overlap here
		// means the exported brushes disagree with the shell used for the spawn.

		Assert.False(SpawnSafety.IsBlocked(spawn, brushes));
	}

	[Fact]
	public void MapExporter_LeavesAnUnblockedSpawnAlone()
	{
		using var temp = new TempDirectory();
		string path = temp.File("spawn-clear.map");

		// The shell centre is 196.8375 X/Y at the default HL1 scale, so the exported origin
		// pins the map centre to the exported geometry instead of the building centroid.
		MapLayout layout = TestHelpers.SimpleLayout(height: 10);
		MapExporter.Export(path, layout, new MapOptions { Target = MapTarget.Hl1 });

		Vec3 spawn = SpawnOrigin(File.ReadAllLines(path), "info_player_start");
		Assert.Equal(196.838, Math.Round(spawn.X, 3));
		Assert.Equal(196.838, Math.Round(spawn.Y, 3));
		Assert.Equal(36.0, Math.Round(spawn.Z, 3));
	}

	[Fact]
	public void MapExporter_SpawnUsesMapCentreNotBuildingCentroid()
	{
		using var temp = new TempDirectory();
		string path = temp.File("spawn-off-centre.map");

		// An 8 m-wide building west of the map centre; the export centre is -236.205 X, 0 Y.
		MapLayout layout = TestHelpers.SimpleLayout(minX: -10, minZ: -5, maxX: -2, maxZ: 5, height: 10);
		MapExporter.Export(path, layout, new MapOptions { Target = MapTarget.Hl1 });

		Vec3 spawn = SpawnOrigin(File.ReadAllLines(path), "info_player_start");
		Assert.Equal(-236.205, Math.Round(spawn.X, 3));
		Assert.Equal(0, Math.Round(spawn.Y, 3));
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
