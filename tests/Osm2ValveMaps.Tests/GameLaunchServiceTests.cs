using Osm2ValveMaps.Core;
using Osm2ValveMaps.Gui.Services;

namespace Osm2ValveMaps.Tests;

public sealed class GameLaunchServiceTests
{
	[Theory]
	[InlineData(MapTarget.Hl1, "Half-Life/hl.exe", "-steam", "-console", "+sv_cheats 1", "+map", "testmap")]
	[InlineData(MapTarget.Cs16, "Half-Life/hl.exe", "-steam", "-game", "cstrike", "-console", "+sv_cheats 1", "+map", "testmap")]
	[InlineData(MapTarget.Sven, "Sven Co-op/svencoop.exe", "-console", "+sv_cheats 1", "+map", "testmap")]
	[InlineData(MapTarget.Hl2, "Half-Life 2/hl2.exe", "-steam", "-game", "hl2", "-console", "+sv_cheats 1", "+map", "testmap")]
	public void Resolve_UsesSteamProfileExecutableAndMapArguments(MapTarget target, string relativeExecutable, params string[] expectedArguments)
	{
		using var temp = new TempDirectory();
		string common = temp.File("common");
		string executable = Path.Combine(common, relativeExecutable.Replace('/', Path.DirectorySeparatorChar));
		Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
		string gameFolder = target switch
		{
			MapTarget.Cs16 => Path.Combine(common, "Half-Life", "cstrike"),
			MapTarget.Sven => Path.Combine(common, "Sven Co-op", "svencoop"),
			MapTarget.Hl2 => Path.Combine(common, "Half-Life 2", "hl2"),
			_ => Path.Combine(common, "Half-Life", "valve")
		};
		string bspDirectory = Path.Combine(gameFolder, "maps");
		Directory.CreateDirectory(bspDirectory);
		File.WriteAllText(executable, "test executable placeholder");
		string bsp = Path.Combine(bspDirectory, "testmap.bsp");
		File.WriteAllText(bsp, "test bsp placeholder");

		GameLaunchPlan plan = GameLaunchService.Resolve(target, bsp, common, null);

		Assert.Equal(executable, plan.ExecutablePath);
		Assert.Equal(Path.GetDirectoryName(executable), plan.WorkingDirectory);
		Assert.Equal(expectedArguments, plan.Arguments);
	}

	[Fact]
	public void Resolve_UsesConfiguredExecutableForXash()
	{
		using var temp = new TempDirectory();
		string common = temp.File("missing-steam-common");
		string xashRoot = temp.File("xash-install");
		string gameDirectory = Path.Combine(xashRoot, "valve");
		string bspDirectory = Path.Combine(gameDirectory, "maps");
		Directory.CreateDirectory(xashRoot);
		Directory.CreateDirectory(bspDirectory);
		string executable = Path.Combine(xashRoot, "xash3d.exe");
		string bsp = Path.Combine(bspDirectory, "compiled.bsp");
		File.WriteAllText(executable, "test executable placeholder");
		File.WriteAllText(bsp, "test bsp placeholder");

		GameLaunchPlan plan = GameLaunchService.Resolve(MapTarget.Xash, bsp, common, executable, gameDirectory);

		Assert.Equal(executable, plan.ExecutablePath);
		Assert.Equal(xashRoot, plan.WorkingDirectory);
		Assert.Equal(new[] { "-game", "valve", "-console", "+sv_cheats 1", "+map", "compiled" }, plan.Arguments);
	}

	[Fact]
	public void Resolve_RejectsMissingBspAndMissingExecutable()
	{
		using var temp = new TempDirectory();
		string common = temp.File("common");
		Directory.CreateDirectory(common);

		Assert.Throws<FileNotFoundException>(() => GameLaunchService.Resolve(MapTarget.Hl1, temp.File("missing.bsp"), common, null));

		string bsp = temp.File("map.bsp");
		File.WriteAllText(bsp, "test bsp placeholder");
		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
			() => GameLaunchService.Resolve(MapTarget.Hl1, bsp, common, null));
		Assert.Contains("hl.exe", exception.Message, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public void Resolve_RejectsBspOutsideTargetGameMapsFolder()
	{
		using var temp = new TempDirectory();
		string common = temp.File("common");
		Directory.CreateDirectory(common);
		string gameDirectory = Path.Combine(common, "Half-Life");
		Directory.CreateDirectory(gameDirectory);
		File.WriteAllText(Path.Combine(gameDirectory, "hl.exe"), "placeholder");
		string bsp = Path.Combine(temp.Path, "compiled", "map.bsp");
		Directory.CreateDirectory(Path.GetDirectoryName(bsp)!);
		File.WriteAllText(bsp, "test bsp placeholder");

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
			() => GameLaunchService.Resolve(MapTarget.Hl1, bsp, common, null));
		Assert.Contains("Set the BSP output directory", exception.Message);
	}

	[Fact]
	public void Resolve_RejectsUnsafeMapBasename()
	{
		using var temp = new TempDirectory();
		string common = temp.File("common");
		Directory.CreateDirectory(common);
		string bsp = temp.File("bad map.bsp");
		File.WriteAllText(bsp, "test bsp placeholder");

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(
			() => GameLaunchService.Resolve(MapTarget.Hl1, bsp, common, null));
		Assert.Contains("cannot be passed safely", exception.Message);
		Assert.Contains("'bad_map'", exception.Message);
	}

	[Fact]
	public void Resolve_UsesExecutableOverrideForSteamProfile()
	{
		using var temp = new TempDirectory();
		string common = temp.File("common");
		Directory.CreateDirectory(common);
		string executable = Path.Combine(temp.Path, "custom", "hl.exe");
		Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
		File.WriteAllText(executable, "test executable placeholder");
		string bspDirectory = Path.Combine(common, "Half-Life", "cstrike", "maps");
		Directory.CreateDirectory(bspDirectory);
		string bsp = Path.Combine(bspDirectory, "map.bsp");
		File.WriteAllText(bsp, "test bsp placeholder");

		GameLaunchPlan plan = GameLaunchService.Resolve(MapTarget.Cs16, bsp, common, executable);

		Assert.Equal(executable, plan.ExecutablePath);
		Assert.Equal(new[] { "-steam", "-game", "cstrike", "-console", "+sv_cheats 1", "+map", "map" }, plan.Arguments);
	}
}
