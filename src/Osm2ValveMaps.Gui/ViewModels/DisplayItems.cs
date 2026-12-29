using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Gui.ViewModels;

/// <summary>A selectable target profile shown in the settings panel.</summary>
public sealed record ProfileOption(MapTarget Target, string Name, string Title, string Description)
{
	public override string ToString() => $"{Name} — {Title}";
}

/// <summary>One validation issue or parser warning shown in the issues panel.</summary>
public sealed class IssueItem
{
	private static readonly IBrush ErrorBrush = new SolidColorBrush(Color.FromRgb(248, 113, 113));
	private static readonly IBrush WarningBrush = new SolidColorBrush(Color.FromRgb(251, 191, 36));
	private static readonly IBrush InfoBrush = new SolidColorBrush(Color.FromRgb(147, 197, 253));

	public IssueSeverity Severity { get; init; }
	public string Code { get; init; } = string.Empty;
	public string Message { get; init; } = string.Empty;
	public double? SuggestedScale { get; init; }
	public IRelayCommand? ApplySuggestedScaleCommand { get; init; }

	public bool HasSuggestedScale => SuggestedScale.HasValue && ApplySuggestedScaleCommand is not null;

	public string SuggestedScaleLabel => SuggestedScale is double scale
		? string.Create(CultureInfo.InvariantCulture, $"Use scale {scale:0.###}")
		: string.Empty;

	public string SeverityLabel => Severity switch
	{
		IssueSeverity.Error => "ERROR",
		IssueSeverity.Warning => "WARNING",
		_ => "INFO"
	};

	public IBrush SeverityBrush => Severity switch
	{
		IssueSeverity.Error => ErrorBrush,
		IssueSeverity.Warning => WarningBrush,
		_ => InfoBrush
	};
}

/// <summary>One exported file shown in the results panel.</summary>
public sealed class ResultItem
{
	private static readonly IBrush VmfBrush = new SolidColorBrush(Color.FromRgb(96, 165, 250));
	private static readonly IBrush MapBrush = new SolidColorBrush(Color.FromRgb(52, 211, 153));
	private static readonly IBrush ObjBrush = new SolidColorBrush(Color.FromRgb(251, 191, 36));
	private static readonly IBrush BspBrush = new SolidColorBrush(Color.FromRgb(192, 132, 252));

	public string FormatLabel { get; init; } = string.Empty;
	public string Summary { get; init; } = string.Empty;
	public string Path { get; init; } = string.Empty;
	public ExportFormat Format { get; init; }
	public bool IsBsp { get; init; }
	public MapTarget? Target { get; init; }

	/// <summary>Resolved WAD file paths injected into the compiled map.</summary>
	public IReadOnlyList<string>? ResolvedWads { get; init; }

	/// <summary>Summary of resolved WAD file names for display.</summary>
	public string? WadSummary => ResolvedWads is { Count: > 0 }
		? string.Join(", ", ResolvedWads.Select(System.IO.Path.GetFileName))
		: null;

	/// <summary>Pre-formatted summary of the compile flags that were applied.</summary>
	public string? CompileFlags { get; init; }

	/// <summary>Detailed per-stage compilation results.</summary>
	public IReadOnlyList<StageSummary>? StageDetails { get; init; }

	public bool HasWads => ResolvedWads is { Count: > 0 };
	public bool HasFlags => !string.IsNullOrEmpty(CompileFlags);
	public bool HasStages => StageDetails is { Count: > 0 };
	public bool HasCompileDetails => HasWads || HasFlags || HasStages;

	public IBrush FormatBrush => IsBsp ? BspBrush : Format switch
	{
		ExportFormat.Vmf => VmfBrush,
		ExportFormat.Map => MapBrush,
		_ => ObjBrush
	};
}

/// <summary>One import-layer toggle shown in the layers panel.</summary>
public partial class LayerToggleItem : ObservableObject
{
	private readonly Action<LayerToggleItem>? _changed;

	public LayerToggleItem(OsmLayer layer, string name, string description, bool isChecked, Action<LayerToggleItem>? changed)
	{
		Layer = layer;
		Name = name;
		Description = description;
		_isChecked = isChecked;
		_changed = changed;
	}

	public OsmLayer Layer { get; }
	public string Name { get; }
	public string Description { get; }

	[ObservableProperty]
	private bool _isChecked;

	partial void OnIsCheckedChanged(bool value) => _changed?.Invoke(this);
}

/// <summary>Per-stage compilation detail for the results panel.</summary>
public sealed record StageSummary(
	string DisplayName,
	string Executable,
	IReadOnlyList<string> Arguments,
	int ExitCode,
	string? OutputTail)
{
	public string ArgumentsText => Arguments.Count == 0 ? string.Empty : string.Join(" ", Arguments);
}
