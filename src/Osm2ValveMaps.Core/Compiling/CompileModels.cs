namespace Osm2ValveMaps.Core;

/// <summary>A step in an external map compiler pipeline.</summary>
public enum CompileStage
{
	Csg,
	Bsp,
	Vis,
	Rad,
	Vbsp,
	Vvis,
	Vrad
}

/// <summary>Settings for locating and running a map compiler toolchain.</summary>
public sealed record CompileOptions
{
	/// <summary>Directory containing the compiler executables (or a parent such as an SDK root).</summary>
	public string? ToolsDirectory { get; init; }

	/// <summary>Game or mod directory: contains gameinfo.txt for Source games, or the WADs/maps folder for GoldSrc.</summary>
	public string? GameDirectory { get; init; }

	/// <summary>Optional override for the directory that receives the compiled BSP.</summary>
	public string? MapsDirectory { get; init; }

	public bool RunVisibility { get; init; } = true;
	public bool RunLighting { get; init; } = true;

	/// <summary>Number of threads passed to compiler tools. Zero means all available logical processors.</summary>
	public int Threads { get; init; }

	/// <summary>Thread count to pass to the compiler toolchain.</summary>
	public int EffectiveThreads => Threads > 0 ? Threads : Math.Max(1, Environment.ProcessorCount);
}

/// <summary>One resolved compiler executable.</summary>
public sealed record CompileTool(CompileStage Stage, string DisplayName, string ExecutablePath);

/// <summary>A validated plan describing how a map source will be compiled and where the BSP will be written.</summary>
public sealed record CompilationPlan(
	MapTarget Target,
	ExportFormat SourceFormat,
	string SourcePath,
	string OutputBspPath,
	IReadOnlyList<CompileTool> Tools,
	IReadOnlyList<string> AutoWads,
	IReadOnlyList<string> WadSearchDirectories,
	string? GameDirectory,
	string ToolchainName,
	bool RunVisibility,
	bool RunLighting,
	int Threads = 0)
{
	public TargetProfile Profile => TargetProfile.From(Target);
	public EngineFamily Family => Profile.Family;
	public int EffectiveThreads => Threads > 0 ? Threads : Math.Max(1, Environment.ProcessorCount);
}

public sealed record CompilePlanResult(CompilationPlan? Plan, IReadOnlyList<ConversionIssue> Issues)
{
	public bool HasErrors => Issues.Any(issue => issue.Severity == IssueSeverity.Error);
	public bool Succeeded => Plan is not null && !HasErrors;
}

/// <summary>Result of one compiler stage that ran (or was explicitly skipped).</summary>
public sealed record CompileStageResult(
	CompileStage Stage,
	string DisplayName,
	string ExecutablePath,
	int ExitCode,
	bool Skipped,
	string Output);

public sealed record CompilationResult(
	bool Succeeded,
	string? OutputPath,
	IReadOnlyList<CompileStageResult> Stages,
	IReadOnlyList<ConversionIssue> Issues)
{
	public bool HasErrors => Issues.Any(issue => issue.Severity == IssueSeverity.Error);
}

/// <summary>Runs an external compiler executable and captures its combined output.</summary>
public interface IProcessRunner
{
	ProcessRunResult Run(string executablePath, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct);
}

public sealed record ProcessRunResult(int ExitCode, string Output, bool Started = true);

public interface ICompilationService
{
	/// <summary>Resolves the toolchain, checks options and computes the destination BSP path without running anything.</summary>
	CompilePlanResult Plan(MapOptions mapOptions, string sourcePath, CompileOptions options);

	/// <summary>Runs the compiler pipeline described by a plan and deploys the compiled BSP.</summary>
	CompilationResult Compile(CompilationPlan plan, CancellationToken ct = default, IProgress<ConversionProgress>? progress = null);
}
