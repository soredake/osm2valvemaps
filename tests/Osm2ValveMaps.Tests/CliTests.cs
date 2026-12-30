using System.Globalization;

using Osm2ValveMaps.Core;
using Osm2ValveMaps.Cli;

namespace Osm2ValveMaps.Tests;

public class CliTests
{
	private static string WriteOsm(TempDirectory temp, string name = "building.osm", string? xml = null)
	{
		string path = temp.File(name);
		File.WriteAllText(path, xml ?? TestHelpers.SimpleOsm);
		return path;
	}

	[Fact]
	public void NoArgumentsAndHelp_PrintUsage()
	{
		foreach ((int exitCode, string stdout, string stderr) in new[]
		{
			TestHelpers.RunCli(),
			TestHelpers.RunCli("--help"),
			TestHelpers.RunCli("-h")
		})
		{
			Assert.Equal(0, exitCode);
			Assert.Equal(string.Empty, stderr);
			Assert.Contains("Usage: osm2valvemaps <input.osm|input.osm.pbf> [options]", stdout);
			Assert.Contains("  --scale <factor>     extra scale multiplier applied after the profile HU/m (default 1.0)", stdout);
			Assert.Contains("Source: 52.49 HU/m; GoldSrc: 39.37 HU/m", stdout);
			foreach (string expected in new[] { "--profile", "hl1", "cs16", "sven", "xash", "hl2", "--scale", "--rotation", "--wad", "--threads", "--verbose" })
				Assert.Contains(expected, stdout);
		}
	}

	[Fact]
	public void Version_PrintsAssemblyVersion()
	{
		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli("--version");

		Assert.Equal(0, exitCode);
		Assert.Equal("1.0.0", stdout.Trim());
		Assert.Equal(string.Empty, stderr);
	}

	[Fact]
	public void InvalidArguments_ReturnNonZeroWithUsefulMessages()
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp);

		AssertCliError(TestHelpers.RunCli("--scale", "2"), "You must provide the input .osm or .osm.pbf file.");
		AssertCliError(TestHelpers.RunCli(temp.File("missing.osm")), "Input file not found:");
		AssertCliError(TestHelpers.RunCli(temp.File("map.txt")), "The input file must have an .osm or .pbf extension.");
		AssertCliError(TestHelpers.RunCli(osm, "--bogus"), "Unknown option: --bogus");
		AssertCliError(TestHelpers.RunCli(osm, "--scale", "abc"), "Invalid --scale value 'abc'. Expected a finite number greater than zero.");
		AssertCliError(TestHelpers.RunCli(osm, "--scale", "0"), "Invalid --scale value '0'. Expected a finite number greater than zero.");
		AssertCliError(TestHelpers.RunCli(osm, "--scale"), "Option --scale requires a value.");
		AssertCliError(TestHelpers.RunCli(osm, "--rotation", "NaN"), "Invalid --rotation value 'NaN'. Expected a finite number of degrees.");
		AssertCliError(TestHelpers.RunCli(osm, "--profile", "quake"), "Unknown --profile 'quake'. Expected hl1, cs16, sven, xash, or hl2.");
		AssertCliError(TestHelpers.RunCli(osm, "--map=yes"), "Option --map does not take a value.");
		AssertCliError(TestHelpers.RunCli(osm, "-novmf"), "-novmf is only valid if -obj or -map is specified.");
		AssertCliError(TestHelpers.RunCli(osm, "--threads", "abc"), "Invalid --threads value 'abc'. Expected an integer greater than zero.");
		AssertCliError(TestHelpers.RunCli(osm, "--threads", "0"), "Invalid --threads value '0'. Expected an integer greater than zero.");
		AssertCliError(TestHelpers.RunCli(osm, "--threads", "-2"), "Invalid --threads value '-2'. Expected an integer greater than zero.");
		AssertCliError(TestHelpers.RunCli(osm, "--threads"), "Option --threads requires a value.");
		AssertCliError(TestHelpers.RunCli(osm, "--threads", "2"), "Compiler options (--tools, --game-dir, --maps-dir, --no-vis, --no-rad, --threads, --only-ents, --incremental-rad) require --compile.");
		AssertCliError(TestHelpers.RunCli(osm, "other.osm"), "Unexpected argument: other.osm");
	}

	[Fact]
	public void VerboseFlag_IsAcceptedWithoutCompile()
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp);

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm, "--verbose");

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		Assert.Contains("vmf: 7 solids, 2 entities (hl2) -> ", stdout);
	}

	[Fact]
	public void InvalidXml_ReturnsErrorWithoutOutputs()
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp, xml: "<osm version=\"0.6\"><way id=\"1\"></osm>");

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm);

		Assert.Equal(1, exitCode);
		Assert.Contains("error: ", stderr);
		Assert.DoesNotContain("obj:", stdout);
		Assert.False(File.Exists(temp.File("building.vmf")));
	}

	[Fact]
	public void DefaultRun_ExportsVmfWithSourceProfile()
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp);

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm);

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		Assert.Contains("Buildings: 1", stdout);
		Assert.Contains("vmf: 7 solids, 2 entities (hl2) -> ", stdout);
		Assert.True(File.Exists(temp.File("building.vmf")));
		Assert.False(File.Exists(temp.File("building.map")));
		Assert.False(File.Exists(temp.File("building.obj")));
		string vmf = File.ReadAllText(temp.File("building.vmf"));
		Assert.Contains("\"classname\" \"info_player_start\"", vmf);
		Assert.Contains("\"material\" \"tools/toolsskybox\"", vmf);
	}

	[Fact]
	public void NonAsciiInputName_TransliteratesOutputsForPlusMap()
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp, "\u0412\u043e\u0434\u043e\u0433\u0440\u0430\u0439 \u043f\u0430\u0440\u0444\u0443\u043c\u0456\u0432.osm");

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm, "-map", "-obj");

		Assert.Equal(0, exitCode);
		Assert.Contains("note: map files are named 'Vodogray_parfumiv'", stderr);
		Assert.True(File.Exists(temp.File("Vodogray_parfumiv.map")));
		Assert.True(File.Exists(temp.File("Vodogray_parfumiv.obj")));
		Assert.True(File.Exists(temp.File("Vodogray_parfumiv.vmf")));
		Assert.False(File.Exists(temp.File("\u0412\u043e\u0434\u043e\u0433\u0440\u0430\u0439 \u043f\u0430\u0440\u0444\u0443\u043c\u0456\u0432.map")));
		Assert.StartsWith("// Game: Half-Life\n// Format: Valve\n// Name: \u0412\u043e\u0434\u043e\u0433\u0440\u0430\u0439 \u043f\u0430\u0440\u0444\u0443\u043c\u0456\u0432\n", File.ReadAllText(temp.File("Vodogray_parfumiv.map")));
		Assert.StartsWith("# Name: \u0412\u043e\u0434\u043e\u0433\u0440\u0430\u0439 \u043f\u0430\u0440\u0444\u0443\u043c\u0456\u0432\n", File.ReadAllText(temp.File("Vodogray_parfumiv.obj")));
	}

	[Fact]
	public void MapOnlyWithoutProfile_UsesGoldSrcDefaultWhileVmfUsesSourceDefault()
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp);

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm, "-map");

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		Assert.Contains("map: 7 brushes, 42 plane definitions, 2 entities (hl1) -> ", stdout);
		Assert.Contains("vmf: 7 solids, 2 entities (hl2) -> ", stdout);
		string map = File.ReadAllText(temp.File("building.map"));
		string vmf = File.ReadAllText(temp.File("building.vmf"));
		Assert.StartsWith("// Game: Half-Life\n", map);
		Assert.Contains("\"classname\" \"info_player_start\"", map);
		Assert.Contains(" OUT_WALL1A ", map);
		Assert.Contains("\"material\" \"tools/toolsskybox\"", vmf);
	}

	[Theory]
	[InlineData("hl1", "Half-Life", "info_player_start")]
	[InlineData("cs16", "Counter-Strike", "info_player_deathmatch")]
	[InlineData("sven", "Sven Co-op", "info_player_start")]
	[InlineData("xash", "Half-Life", "info_player_start")]
	[InlineData("hl2", "Half-Life 2", "info_player_start")]
	public void ExplicitProfile_AcceptsAllFiveProfilesAndAppliesToMap(string profile, string gameTitle, string spawnClass)
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp);

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm, "-map", "-novmf", "--profile", profile);

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		int expectedEntities = profile == "cs16" ? 3 : 2;
		int expectedBrushes = profile == "cs16" ? 8 : 7;
		int expectedPlanes = profile == "cs16" ? 48 : 42;
		Assert.Contains($"map: {expectedBrushes} brushes, {expectedPlanes} plane definitions, {expectedEntities} entities ({profile}) -> ", stdout);
		string map = File.ReadAllText(temp.File("building.map"));
		Assert.StartsWith($"// Game: {gameTitle}\n", map);
		Assert.Contains($"\"classname\" \"{spawnClass}\"", map);
		Assert.False(File.Exists(temp.File("building.vmf")));
	}

	[Fact]
	public void ExplicitProfile_AppliesToEveryExportedFormat()
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp);

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm, "-map", "--profile", "cs16");

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		Assert.Contains("map: 8 brushes, 48 plane definitions, 3 entities (cs16) -> ", stdout);
		Assert.Contains("vmf: 7 solids, 2 entities (cs16) -> ", stdout);
		string map = File.ReadAllText(temp.File("building.map"));
		string vmf = File.ReadAllText(temp.File("building.vmf"));
		Assert.StartsWith("// Game: Counter-Strike\n", map);
		Assert.Contains("\"classname\" \"info_player_deathmatch\"", map);
		Assert.DoesNotContain("\"classname\" \"info_player_start\"", map);
		Assert.Contains("\"classname\" \"info_player_deathmatch\"", vmf);
		Assert.Contains("\"material\" \"OUT_WALL1A\"", vmf);
		Assert.DoesNotContain("\"material\" \"building_template/building_template007c\"", vmf);
	}

	[Fact]
	public void InlineProfileValue_AppliesHl2MaterialPathsToMap()
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp);

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm, "--profile=hl2", "-map");

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		Assert.Contains("map: 7 brushes, 42 plane definitions, 2 entities (hl2) -> ", stdout);
		Assert.Contains("vmf: 7 solids, 2 entities (hl2) -> ", stdout);
		string map = File.ReadAllText(temp.File("building.map"));
		Assert.StartsWith("// Game: Half-Life 2\n", map);
		Assert.Contains(" building_template/building_template007c ", map);
	}

	[Fact]
	public void ExplicitHl1Profile_AppliesGoldSrcMaterialsToVmf()
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp);

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm, "--profile", "hl1");

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		Assert.Contains("vmf: 7 solids, 2 entities (hl1) -> ", stdout);
		Assert.False(File.Exists(temp.File("building.map")));
		string vmf = File.ReadAllText(temp.File("building.vmf"));
		Assert.Contains("\"material\" \"OUT_WALL1A\"", vmf);
		Assert.Contains("\"material\" \"SKY\"", vmf);
		Assert.DoesNotContain("\"material\" \"building_template/building_template007c\"", vmf);
	}

	[Fact]
	public void TargetAlias_IsAcceptedForBackwardCompatibility()
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp);

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm, "-map", "-novmf", "--target", "xash");

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		Assert.Contains("map: 7 brushes, 42 plane definitions, 2 entities (xash) -> ", stdout);
	}

	[Fact]
	public void ScaleLimitFailure_ReturnsErrorBeforeWritingAnyOutput()
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp);

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm, "-map", "-obj", "-novmf", "--scale", "50");

		Assert.Equal(1, exitCode);
		Assert.Contains("exceeds the hl1 world limit", stderr);
		Assert.Contains("±4096", stderr);
		Assert.Contains("--scale", stderr);
		Assert.DoesNotContain("obj:", stdout);
		Assert.DoesNotContain("map:", stdout);
		Assert.False(File.Exists(temp.File("building.map")));
		Assert.False(File.Exists(temp.File("building.obj")));
		Assert.False(File.Exists(temp.File("building.mtl")));
		Assert.False(File.Exists(temp.File("building.vmf")));
	}

	[Fact]
	public void LargerProfile_AllowsScaleThatHl1Rejects()
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp);

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm, "-map", "-novmf", "--scale", "50", "--profile", "sven");

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		Assert.Contains("map: 7 brushes, 42 plane definitions, 2 entities (sven) -> ", stdout);
		string map = File.ReadAllText(temp.File("building.map"));
		Assert.StartsWith("// Game: Sven Co-op\n", map);
		Assert.Contains("\"classname\" \"info_player_start\"", map);
	}

	[Fact]
	public void InvalidGoldSrcTextureOverride_FailsBeforeWritingOutput()
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp);

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm, "-map", "-novmf", "--wall", "THIS_NAME_IS_TOO_LONG");

		Assert.Equal(1, exitCode);
		Assert.Contains("longer than 15 characters", stderr);
		Assert.DoesNotContain("map:", stdout);
		Assert.False(File.Exists(temp.File("building.map")));
	}

	[Fact]
	public void WadAndMaterialOverrides_ApplyToMapExport()
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp);

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(
			osm, "-map", "-novmf", "--scale=0.5", "--rotation=90", "--wad=halflife.wad", "--wall=MYWALL", "--roof=MYROOF");

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		string map = File.ReadAllText(temp.File("building.map"));
		Assert.Contains("\"wad\" \"halflife.wad\"", map);
		Assert.Contains(" MYWALL ", map);
		Assert.Contains(" MYROOF ", map);
		Assert.Contains(" C1A0_LABFLRB ", map); // ceiling override not supplied, so the default remains
	}

	[Fact]
	public void ObjExport_UppercaseExtensionAndScale_ProducesExpectedFiles()
	{
		using var temp = new TempDirectory();
		string osm = WriteOsm(temp, "BUILDING.OSM");
		string expectedObj = Path.ChangeExtension(osm, ".obj");
		string expectedMtl = Path.ChangeExtension(osm, ".mtl");

		(int exitCode, string stdout, string stderr) = TestHelpers.RunCli(osm, "-obj", "-novmf", "--scale", "0.5");

		Assert.Equal(0, exitCode);
		Assert.Equal(string.Empty, stderr);
		Assert.Contains($"obj: 24 vertices, 6 faces -> {expectedObj}", stdout);
		Assert.True(File.Exists(expectedObj));
		Assert.True(File.Exists(expectedMtl));
		Assert.False(File.Exists(osm + ".obj"));
		Assert.False(File.Exists(Path.ChangeExtension(osm, ".vmf")));
		Assert.False(File.Exists(Path.ChangeExtension(osm, ".map")));
		string obj = File.ReadAllText(expectedObj);
		Assert.StartsWith("mtllib BUILDING.mtl\n", obj);
		Assert.Contains("o BUILDING\n", obj);
		List<double[]> vertices = obj.Split('\n')
			.Where(line => line.StartsWith("v ", StringComparison.Ordinal))
			.Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1..]
				.Select(value => double.Parse(value, CultureInfo.InvariantCulture)).ToArray())
			.ToList();
		Assert.Equal(24, vertices.Count);
		Assert.Equal(10 * MapOptions.BaseUnitsPerMeter * 0.5, vertices.Max(vertex => vertex[1]), 6); // 10 m × Source HU/m × user scale
		Assert.Equal(4 * MapOptions.BaseUnitsPerMeter * 0.5, vertices.Min(vertex => vertex[1]), 6); // 4 m × Source HU/m × user scale
		// 0.00005° of longitude at the equator is 5.56 m of ground distance; UTM zone 31
		// (central meridian 3°E) scales the 0.0001° square to about 11.11 m across.
		double expectedHalfExtent = 0.00005 * (MapProjection.EarthRadiusMeters * Math.PI / 180.0) * 0.5 * MapOptions.BaseUnitsPerMeter;
		Assert.InRange(vertices.Max(vertex => vertex[0]), expectedHalfExtent * 0.995, expectedHalfExtent * 1.01);
		Assert.InRange(Math.Abs(vertices.Min(vertex => vertex[2])), expectedHalfExtent * 0.995, expectedHalfExtent * 1.01);
	}

	private static void AssertCliError((int ExitCode, string Stdout, string Stderr) result, string expectedMessage)
	{
		Assert.Equal(1, result.ExitCode);
		Assert.Contains(expectedMessage, result.Stderr);
	}
}
