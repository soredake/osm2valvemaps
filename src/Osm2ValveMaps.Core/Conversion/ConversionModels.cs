namespace Osm2ValveMaps.Core;

public enum ExportFormat
{
	Vmf,
	Map,
	Obj
}

public enum IssueSeverity
{
	Info,
	Warning,
	Error
}

public enum ConversionPhase
{
	Loading,
	Partitioning,
	Validating,
	Exporting,
	Compiling,
	Completed
}

public sealed record ConversionProgress(ConversionPhase Phase, string Message, int Current = 0, int Total = 0)
{
	public double? Percent => Total > 0
		? Math.Clamp((double)Current / Total * 100.0, 0.0, 100.0)
		: null;
}

/// <summary>An OSM document parsed once by the conversion service and reused across analyses and exports.</summary>
public sealed class LoadedMap
{
	internal LoadedMap(string inputPath, OsmMap map)
	{
		InputPath = inputPath;
		Map = map;
	}

	public string InputPath { get; }
	public OsmMap Map { get; }

	/// <summary>
	/// Returns a copy of this loaded map backed by a transformed <see cref="OsmMap"/>
	/// (for example after enriching buildings from Overture Maps) with fresh layout caches.
	/// </summary>
	public LoadedMap WithMap(OsmMap map)
	{
		ArgumentNullException.ThrowIfNull(map);
		if (ReferenceEquals(map, Map))
			return this;
		return new LoadedMap(InputPath, map);
	}

	/// <summary>Projected layouts cached by rotation and region, since projection does not depend on scale, profile, or materials.</summary>
	internal Dictionary<LayoutKey, MapLayout> Layouts { get; } = new();
	internal object LayoutLock { get; } = new();
}

internal readonly record struct LayoutKey(
	double RotationDegrees,
	GeoBounds? Bounds,
	int LayerMask,
	bool ImportRoads,
	bool ImportVegetation);

public sealed record ConversionJob(ExportFormat Format, MapOptions Options, string OutputPath);

public sealed record ConversionRequest(IReadOnlyList<ConversionJob> Jobs, bool OverwriteExisting = false);

public sealed record ConversionIssue(
	IssueSeverity Severity,
	string Code,
	string Message,
	string? Field = null,
	double? SuggestedScale = null);

public sealed record ConversionFileResult(ExportFormat Format, string Path, string Summary, MapStats? Stats = null);

public sealed record ConversionResult(IReadOnlyList<ConversionFileResult> Files, IReadOnlyList<ConversionIssue> Issues)
{
	public bool HasErrors => Issues.Any(issue => issue.Severity == IssueSeverity.Error);
	public bool Succeeded => !HasErrors && Files.Count > 0;
}

public sealed class ConversionAnalysis
{
	internal ConversionAnalysis(
		MapOptions options,
		ConversionPreview preview,
		IReadOnlyList<ConversionIssue> issues,
		IReadOnlyList<string> warnings,
		int skippedBuildings,
		MapLayout layout)
	{
		Options = options;
		Preview = preview;
		Issues = issues;
		Warnings = warnings;
		SkippedBuildings = skippedBuildings;
		Layout = layout;
	}

	public MapOptions Options { get; }
	public ConversionPreview Preview { get; }
	public IReadOnlyList<ConversionIssue> Issues { get; }
	public IReadOnlyList<string> Warnings { get; }
	public int SkippedBuildings { get; }
	public bool HasErrors => Issues.Any(issue => issue.Severity == IssueSeverity.Error);

	internal MapLayout Layout { get; }
}

public interface IConversionService
{
	LoadedMap Load(string inputPath, CancellationToken ct = default, IProgress<ConversionProgress>? progress = null);

	ConversionAnalysis Analyze(
		LoadedMap map,
		MapOptions options,
		CancellationToken ct = default,
		IProgress<ConversionProgress>? progress = null);

	ConversionResult Convert(
		LoadedMap map,
		ConversionRequest request,
		CancellationToken ct = default,
		IProgress<ConversionProgress>? progress = null);
}
