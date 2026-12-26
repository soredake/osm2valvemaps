using System.Runtime.Intrinsics.X86;
using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public sealed class CompilationServiceTests
{
	[Fact]
	public void Compile_AddsWarningWhenMapReferencesTextureMissingFromAvailableWads()
	{
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);
		string map = File.ReadAllText(mapPath).Replace(" WALL ", " MISSING ");
		File.WriteAllText(mapPath, map.Replace("\"wad\" \"\"", "\"wad\" \"textures.wad\""));
		string wadPath = temp.File("textures.wad");
		File.WriteAllBytes(wadPath, CreateTestWad("OTHER"));
		CompilationPlan plan = CreatePlan(temp, mapPath) with { AutoWads = [wadPath] };

		CompilationResult result = new CompilationService(new FailingProcessRunner(CompileStage.Csg, "expected test failure")).Compile(plan);

		ConversionIssue issue = Assert.Single(result.Issues, issue => issue.Code == "compile.texture-missing");
		Assert.Equal(IssueSeverity.Warning, issue.Severity);
		Assert.Contains("MISSING", issue.Message);
	}

	[Fact]
	public void Compile_DoesNotWarnForMapTexturePresentInWadDirectory()
	{
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);
		string wadPath = temp.File("textures.wad");
		File.WriteAllBytes(wadPath, CreateTestWad("WALL"));
		CompilationPlan plan = CreatePlan(temp, mapPath) with { AutoWads = [wadPath] };

		CompilationResult result = new CompilationService(new FailingProcessRunner(CompileStage.Csg, "expected test failure")).Compile(plan);

		Assert.DoesNotContain(result.Issues, issue => issue.Code == "compile.texture-missing");
	}

	private static byte[] CreateTestWad(string textureName)
	{
		byte[] wad = new byte[44];
		System.Text.Encoding.ASCII.GetBytes("WAD3").CopyTo(wad, 0);
		System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(wad.AsSpan(4), 1);
		System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(wad.AsSpan(8), 12);
		System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(wad.AsSpan(12), 0);
		System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(wad.AsSpan(16), 1);
		System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(wad.AsSpan(20), 1);
		wad[24] = 0x43;
		wad[25] = 0;
		wad[26] = 0;
		wad[27] = 0;
		System.Text.Encoding.ASCII.GetBytes(textureName).CopyTo(wad, 28);
		return wad;
	}

	[Fact]
	public void Compile_AddsPlaneCountAndGuidanceWhenCsgReportsInternalPlaneLimit()
	{
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);
		CompilationPlan plan = CreatePlan(temp, mapPath);
		var service = new CompilationService(new FailingProcessRunner(CompileStage.Csg, "Exceeded MAX_INTERNAL_MAP_PLANES"));
		CompilationResult result = service.Compile(plan);

		Assert.False(result.Succeeded);
		ConversionIssue issue = Assert.Single(result.Issues);
		Assert.Contains("Exceeded MAX_INTERNAL_MAP_PLANES", issue.Message);
		Assert.Contains("The MAP has 4 face plane definitions", issue.Message);
		Assert.Contains("Reduce the map area or simplify building footprints", issue.Message);
		Assert.Contains("changing scale alone is not a reliable fix", issue.Message);
	}

	[Fact]
	public void Compile_AddsSourceGeometryGuidanceWhenBspReportsVertexLimit()
	{
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);

		CompilationPlan plan = CreatePlan(temp, mapPath);
		var service = new CompilationService(new FailingProcessRunner(
			CompileStage.Bsp,
			"Error: Exceeded MAX_MAP_VERTS"));

		CompilationResult result = service.Compile(plan);

		Assert.False(result.Succeeded);
		ConversionIssue issue = Assert.Single(result.Issues);
		Assert.Contains("generated vertex limit", issue.Message);
		Assert.Contains("4 source face plane definitions", issue.Message);
		Assert.Contains("Reduce the geographic area or simplify building footprints", issue.Message);
		Assert.Contains("scale may change BSP splits but does not remove source faces", issue.Message);
	}

	[Fact]
	public void Compile_AddsCollisionHullGuidanceWhenBspReportsClipnodeLimit()
	{
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);
		CompilationPlan plan = CreatePlan(temp, mapPath);
		var service = new CompilationService(new FailingProcessRunner(
			CompileStage.Bsp,
			"Error: Exceeded MAX_MAP_CLIPNODES"));

		CompilationResult result = service.Compile(plan);

		Assert.False(result.Succeeded);
		ConversionIssue issue = Assert.Single(result.Issues);
		Assert.Contains("collision-hull clipnode limit", issue.Message);
		Assert.Contains("--tile auto", issue.Message);
	}

	[Fact]
	public void Compile_AddsWadGuidanceWhenCsgReportsMissingTexture()
	{
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);
		CompilationPlan plan = CreatePlan(temp, mapPath);
		var service = new CompilationService(new FailingProcessRunner(
			CompileStage.Csg,
			"Warning: ::FindTexture() texture ASPHALT1 not found!\nError: ::LoadLump() texture ASPHALT1 not found!"));

		CompilationResult result = service.Compile(plan);

		Assert.False(result.Succeeded);
		ConversionIssue issue = Assert.Single(result.Issues);
		Assert.Contains("do not contain texture 'ASPHALT1'", issue.Message);
		Assert.Contains("--road/--grass/--wall/--ground", issue.Message);
	}

	[Fact]
	public void Compile_PassesConfiguredThreadsToEveryCompilerStage()
	{
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);
		CompilationPlan plan = new(
			MapTarget.Sven,
			ExportFormat.Map,
			mapPath,
			temp.File("maps/city.bsp"),
			[
				new CompileTool(CompileStage.Csg, "CSG", "fake-csg.exe"),
				new CompileTool(CompileStage.Bsp, "BSP", "fake-bsp.exe"),
				new CompileTool(CompileStage.Vis, "VIS", "fake-vis.exe"),
				new CompileTool(CompileStage.Rad, "RAD", "fake-rad.exe")
			],
			[],
			[],
			null,
			"Sven Co-op SDK",
			RunVisibility: true,
			RunLighting: true,
			Threads: 3,
			SuppressConsole: true); // Default is true, so -console 0 is expected
		var runner = new CapturingProcessRunner("fake-rad.exe");

		new CompilationService(runner).Compile(plan);

		Assert.Equal(
			["-threads", "3", "-console", "0", "-nowadtextures", "city.map"],
			runner.Calls.Single(call => call.Executable == "fake-csg.exe").Arguments);
		Assert.Equal(
			["-threads", "3", "-console", "0", "city"],
			runner.Calls.Single(call => call.Executable == "fake-bsp.exe").Arguments);
		Assert.Equal(
			["-threads", "3", "-console", "0", "city"],
			runner.Calls.Single(call => call.Executable == "fake-vis.exe").Arguments);
		Assert.Equal(
			["-threads", "3", "-console", "0", "city"],
			runner.Calls.Single(call => call.Executable == "fake-rad.exe").Arguments);
	}

	[Fact]
	public void Compile_PassesGameDirectoryToEverySourceCompilerStage()
	{
		// VVIS and VRAD look up gameinfo.txt relative to -game; without it they run from
		// the staging directory and fail with "Unable to find gameinfo.txt".
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);
		string gameDirectory = temp.File("hl2");
		Directory.CreateDirectory(gameDirectory);
		CompilationPlan plan = new(
			MapTarget.Hl2,
			ExportFormat.Map,
			mapPath,
			temp.File("maps/city.bsp"),
			[
				new CompileTool(CompileStage.Vbsp, "VBSP", "vbsp.exe"),
				new CompileTool(CompileStage.Vvis, "VVIS", "vvis.exe"),
				new CompileTool(CompileStage.Vrad, "VRAD", "vrad.exe")
			],
			[],
			[],
			gameDirectory,
			"Source SDK",
			RunVisibility: true,
			RunLighting: true,
			Threads: 3);
		var runner = new CapturingProcessRunner("none.exe");

		new CompilationService(runner).Compile(plan);

		foreach (string executable in new[] { "vbsp.exe", "vvis.exe", "vrad.exe" })
		{
			IReadOnlyList<string> arguments = runner.Calls.Single(call => call.Executable == executable).Arguments;
			int index = arguments.ToList().IndexOf("-game");
			Assert.True(index >= 0, $"{executable} was not passed -game.");
			Assert.Equal(gameDirectory, arguments[index + 1]);
		}
	}

	[Fact]
	public void Compile_FastVisAndRadAddFastOnlyToTheirStages()
	{
		// Verification runs pass --fast-vis/--fast-rad: full VIS took over 15 minutes on one
		// city tile, -fast finishes in seconds. The flags must not reach CSG or BSP.
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);
		CompilationPlan plan = new(
			MapTarget.Sven,
			ExportFormat.Map,
			mapPath,
			temp.File("maps/city.bsp"),
			[
				new CompileTool(CompileStage.Csg, "CSG", "fake-csg.exe"),
				new CompileTool(CompileStage.Bsp, "BSP", "fake-bsp.exe"),
				new CompileTool(CompileStage.Vis, "VIS", "fake-vis.exe"),
				new CompileTool(CompileStage.Rad, "RAD", "fake-rad.exe")
			],
			[],
			[],
			null,
			"Sven Co-op SDK",
			RunVisibility: true,
			RunLighting: true,
			Threads: 3,
			SuppressConsole: true,
			FastVis: true,
			FastRad: true);
		var runner = new CapturingProcessRunner("none.exe");

		new CompilationService(runner).Compile(plan);

		Assert.Contains("-fast", runner.Calls.Single(call => call.Executable == "fake-vis.exe").Arguments);
		Assert.Contains("-fast", runner.Calls.Single(call => call.Executable == "fake-rad.exe").Arguments);
		Assert.DoesNotContain("-fast", runner.Calls.Single(call => call.Executable == "fake-csg.exe").Arguments);
		Assert.DoesNotContain("-fast", runner.Calls.Single(call => call.Executable == "fake-bsp.exe").Arguments);

		// Default stays full quality: fast stages are opt-in, not forced.
		Assert.False(new CompileOptions().FastVis);
		Assert.False(new CompileOptions().FastRad);
	}

	[Fact]
	public void Compile_RetriesVisOnceWhenItFailsOnFirstLaunch()
	{
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);
		CompilationPlan plan = new(
			MapTarget.Sven,
			ExportFormat.Map,
			mapPath,
			temp.File("maps/city.bsp"),
			[
				new CompileTool(CompileStage.Csg, "CSG", "fake-csg.exe"),
				new CompileTool(CompileStage.Bsp, "BSP", "fake-bsp.exe"),
				new CompileTool(CompileStage.Vis, "VIS", "fake-vis.exe"),
				new CompileTool(CompileStage.Rad, "RAD", "fake-rad.exe")
			],
			[],
			[],
			null,
			"Sven Co-op SDK",
			RunVisibility: true,
			RunLighting: false,
			Threads: 3,
			SuppressConsole: true,
			FastVis: true);
		var runner = new FlakyVisProcessRunner();

		CompilationResult result = new CompilationService(runner).Compile(plan);

		Assert.True(result.Succeeded);
		Assert.Equal(2, runner.VisCalls);
	}

	[Fact]
	public void Compile_PassesVerboseFlagToEveryGoldSrcCompilerStageWhenEnabled()
	{
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);
		CompilationPlan plan = new(
			MapTarget.Sven,
			ExportFormat.Map,
			mapPath,
			temp.File("maps/city.bsp"),
			[
				new CompileTool(CompileStage.Csg, "CSG", "fake-csg.exe"),
				new CompileTool(CompileStage.Bsp, "BSP", "fake-bsp.exe"),
				new CompileTool(CompileStage.Vis, "VIS", "fake-vis.exe"),
				new CompileTool(CompileStage.Rad, "RAD", "fake-rad.exe")
			],
			[],
			[],
			null,
			"Sven Co-op SDK",
			RunVisibility: true,
			RunLighting: true,
			Threads: 3,
			SuppressConsole: true,
			Verbose: true);
		var runner = new CapturingProcessRunner("none.exe");

		CompilationResult result = new CompilationService(runner).Compile(plan);

		Assert.True(result.Succeeded);
		Assert.All(runner.Calls, call => Assert.Contains("-verbose", call.Arguments));
		Assert.All(result.Stages, stage => Assert.Contains("-verbose", stage.Arguments!));
	}

	[Fact]
	public void Compile_DefaultsThreadsToAllAvailableProcessors()
	{
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);
		CompilationPlan plan = CreatePlan(temp, mapPath);
		var runner = new CapturingProcessRunner("fake-bsp.exe");
		string expectedThreads = Math.Max(1, Environment.ProcessorCount).ToString(System.Globalization.CultureInfo.InvariantCulture);

		new CompilationService(runner).Compile(plan);

		foreach (ProcessInvocation call in runner.Calls)
			Assert.Equal(["-threads", expectedThreads], call.Arguments.Take(2).ToArray());
		Assert.Equal(0, new CompileOptions().Threads);
		Assert.Equal(Math.Max(1, Environment.ProcessorCount), new CompileOptions().EffectiveThreads);
		Assert.Equal(7, new CompileOptions { Threads = 7 }.EffectiveThreads);
	}

	[Fact]
	public void Plan_PrefersRegularSvenCompilerVariantsOverAvx2()
	{
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);
		string toolsDirectory = temp.File("tools");
		Directory.CreateDirectory(toolsDirectory);
		foreach (string prefix in new[] { "SC-CSG", "SC-BSP", "SC-VIS", "SC-RAD" })
		{
			File.WriteAllBytes(Path.Combine(toolsDirectory, prefix + "_x64.exe"), []);
			File.WriteAllBytes(Path.Combine(toolsDirectory, prefix + "_x64_AVX2.exe"), []);
		}

		CompilePlanResult result = new CompilationService().Plan(
			new MapOptions { Target = MapTarget.Sven, Wad = "halflife.wad" },
			mapPath,
			new CompileOptions { ToolsDirectory = toolsDirectory });

		Assert.True(result.Succeeded, string.Join("\n", result.Issues.Select(issue => issue.Message)));
		Assert.Collection(
			result.Plan!.Tools,
			tool => Assert.EndsWith("SC-CSG_x64.exe", tool.ExecutablePath),
			tool => Assert.EndsWith("SC-BSP_x64.exe", tool.ExecutablePath),
			tool => Assert.EndsWith("SC-VIS_x64.exe", tool.ExecutablePath),
			tool => Assert.EndsWith("SC-RAD_x64.exe", tool.ExecutablePath));
		Assert.DoesNotContain(result.Plan.Tools, tool => tool.ExecutablePath.Contains("AVX2", StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public void Plan_FallsBackToRegularSvenCompilersWhenAvx2VariantsAreMissing()
	{
		using var temp = new TempDirectory();
		string mapPath = CreateMap(temp);
		string toolsDirectory = temp.File("tools");
		Directory.CreateDirectory(toolsDirectory);
		foreach (string prefix in new[] { "SC-CSG", "SC-BSP", "SC-VIS", "SC-RAD" })
			File.WriteAllBytes(Path.Combine(toolsDirectory, prefix + "_x64.exe"), []);

		CompilePlanResult result = new CompilationService().Plan(
			new MapOptions { Target = MapTarget.Sven, Wad = "halflife.wad" },
			mapPath,
			new CompileOptions { ToolsDirectory = toolsDirectory });

		Assert.True(result.Succeeded, string.Join("\n", result.Issues.Select(issue => issue.Message)));
		Assert.All(result.Plan!.Tools, tool => Assert.EndsWith("_x64.exe", tool.ExecutablePath));
		Assert.DoesNotContain(result.Plan.Tools, tool => tool.ExecutablePath.Contains("AVX2", StringComparison.OrdinalIgnoreCase));
	}

	private static string CreateMap(TempDirectory temp)
	{
		string mapPath = temp.File("city.map");
		File.WriteAllText(mapPath, """
			{
			"classname" "worldspawn"
			"wad" ""
			{
			(0 0 0) (0 1 0) (1 1 0) WALL [ 1 0 0 0 ] [ 0 0 -1 0 ] 0 1 1
			(0 0 0) (1 0 0) (1 1 0) WALL [ 1 0 0 0 ] [ 0 0 -1 0 ] 0 1 1
			(0 0 0) (1 0 0) (1 0 1) WALL [ 1 0 0 0 ] [ 0 0 -1 0 ] 0 1 1
			(0 0 0) (0 0 1) (1 0 1) WALL [ 1 0 0 0 ] [ 0 0 -1 0 ] 0 1 1
			}
			}
			""");
		return mapPath;
	}

	private static CompilationPlan CreatePlan(TempDirectory temp, string mapPath)
	{
		return new CompilationPlan(
			MapTarget.Sven,
			ExportFormat.Map,
			mapPath,
			temp.File("maps/city.bsp"),
			[
				new CompileTool(CompileStage.Csg, "CSG", "fake-csg.exe"),
				new CompileTool(CompileStage.Bsp, "BSP", "fake-bsp.exe")
			],
			[],
			[],
			null,
			"Sven Co-op SDK",
			RunVisibility: false,
			RunLighting: false);
	}

	private sealed class FailingProcessRunner(CompileStage failureStage, string output) : IProcessRunner
	{
		public ProcessRunResult Run(string executablePath, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
		{
			CompileStage currentStage = Path.GetFileNameWithoutExtension(executablePath) == "fake-csg"
				? CompileStage.Csg
				: CompileStage.Bsp;
			return currentStage == failureStage
				? new ProcessRunResult(1, output, Started: true)
				: new ProcessRunResult(0, "ok", Started: true);
		}
	}

	private sealed record ProcessInvocation(string Executable, IReadOnlyList<string> Arguments);

	private sealed class FlakyVisProcessRunner : IProcessRunner
	{
		public int VisCalls { get; private set; }

		public ProcessRunResult Run(string executablePath, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
		{
			string executableName = Path.GetFileName(executablePath);
			if (string.Equals(executableName, "fake-bsp.exe", StringComparison.OrdinalIgnoreCase))
			{
				File.WriteAllBytes(Path.Combine(workingDirectory, "city.bsp"), []);
			}

			if (string.Equals(executableName, "fake-vis.exe", StringComparison.OrdinalIgnoreCase))
			{
				VisCalls++;
				return VisCalls == 1
					? new ProcessRunResult(1, ">> There was a problem compiling the map.", Started: true)
					: new ProcessRunResult(0, "ok", Started: true);
			}

			return new ProcessRunResult(0, "ok", Started: true);
		}
	}

	private sealed class CapturingProcessRunner(string failExecutable) : IProcessRunner
	{
		public List<ProcessInvocation> Calls { get; } = [];

		public ProcessRunResult Run(string executablePath, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
		{
			Calls.Add(new ProcessInvocation(executablePath, arguments.ToArray()));
			string executableName = Path.GetFileName(executablePath);
			if (string.Equals(executableName, "fake-bsp.exe", StringComparison.OrdinalIgnoreCase))
			{
				File.WriteAllBytes(Path.Combine(workingDirectory, "city.bsp"), []);
			}

			bool shouldFail = string.Equals(executableName, failExecutable, StringComparison.OrdinalIgnoreCase);
			return shouldFail
				? new ProcessRunResult(1, "intentional test stop", Started: true)
				: new ProcessRunResult(0, "ok", Started: true);
		}
	}
}
