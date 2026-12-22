using Osm2ValveMaps.Core;
using Osm2ValveMaps.Gui.Services;

namespace Osm2ValveMaps.Tests;

internal sealed class FakeCompilationService : ICompilationService
{
	public CompileOptions? LastOptions { get; private set; }
	public CompilationPlan? LastPlan { get; private set; }

	public CompilePlanResult Plan(MapOptions mapOptions, string sourcePath, CompileOptions options)
	{
		LastOptions = options;
		string bspPath = Path.Combine(Path.GetDirectoryName(sourcePath)!, Path.GetFileNameWithoutExtension(sourcePath) + ".bsp");
		var plan = new CompilationPlan(
			mapOptions.Target,
			mapOptions.TargetProfile.Family == EngineFamily.Source ? ExportFormat.Vmf : ExportFormat.Map,
			sourcePath,
			bspPath,
			[],
			[],
			[],
			options.GameDirectory,
			"Fake toolchain",
			options.RunVisibility,
			options.RunLighting,
			options.Threads,
			options.SuppressConsole,
			options.FastVis,
			options.FastRad,
			options.VisMaxDistance,
			options.LowMemoryRad,
			options.TexDataKb,
			options.LightDataKb,
			options.Verbose,
			options.OnlyEntities,
			options.IncrementalRad);
		LastPlan = plan;
		return new CompilePlanResult(plan, []);
	}

	public CompilationResult Compile(CompilationPlan plan, CancellationToken ct = default, IProgress<ConversionProgress>? progress = null)
	{
		ct.ThrowIfCancellationRequested();
		Directory.CreateDirectory(Path.GetDirectoryName(plan.OutputBspPath)!);
		File.WriteAllText(plan.OutputBspPath, "test bsp placeholder");
		return new CompilationResult(true, plan.OutputBspPath, [new CompileStageResult(CompileStage.Csg, "CSG", "fake", 0, false, "")], []);
	}
}

internal sealed class RecordingGameLauncher : IGameLauncher
{
	public MapTarget? Target { get; private set; }
	public string? BspPath { get; private set; }
	public string? CommonDirectory { get; private set; }
	public string? ExecutableOverride { get; private set; }
	public string? GameDirectory { get; private set; }
	public bool ThrowOnLaunch { get; set; }

	public void Launch(MapTarget target, string bspPath, string commonDirectory, string? executableOverride, string? gameDirectory = null)
	{
		Target = target;
		BspPath = bspPath;
		CommonDirectory = commonDirectory;
		ExecutableOverride = executableOverride;
		GameDirectory = gameDirectory;
		if (ThrowOnLaunch)
			throw new InvalidOperationException("fake launch failure");
	}
}
