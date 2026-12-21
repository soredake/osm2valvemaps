using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Osm2ValveMaps.Core;
using Osm2ValveMaps.Gui.Services;

namespace Osm2ValveMaps.Gui.ViewModels;

/// <summary>State and commands for the main window: map loading, analysis, preview, and export.</summary>
public partial class MainWindowViewModel : ObservableObject
{
	public static IReadOnlyList<ProfileOption> AllProfiles { get; } =
	[
		new(MapTarget.Hl2, "hl2", "Half-Life 2", "Source engine · ±16384 units · spawn info_player_start · Source VMF materials"),
		new(MapTarget.Hl1, "hl1", "Half-Life", "GoldSrc · ±4096 units · spawn info_player_start · stock WAD textures"),
		new(MapTarget.Cs16, "cs16", "Counter-Strike", "GoldSrc · ±4096 units · spawn info_player_deathmatch · stock WAD textures"),
		new(MapTarget.Sven, "sven", "Sven Co-op", "GoldSrc · ±131072 units (largemap_aware) · spawn info_player_start"),
		new(MapTarget.Xash, "xash", "Xash3D FWGS", "GoldSrc · ±16384 units (Big World) · spawn info_player_start")
	];

	private readonly IConversionService _service;
	private readonly ICompilationService _compiler;
	private readonly ISettingsStore _settingsStore;
	private readonly IDialogService _dialogs;
	private readonly TimeSpan _analysisDebounce;
	private readonly AppSettings _settings;

	private LoadedMap? _loadedMap;
	private CancellationTokenSource? _loadCts;
	private CancellationTokenSource? _analysisCts;
	private CancellationTokenSource? _exportCts;
	private int _analysisVersion;
	private int _exportVersion;
	private List<ConversionIssue> _analysisVisibleIssues = [];
	private List<ConversionIssue> _exportIssues = [];
	private List<ConversionIssue> _compileIssues = [];
	private bool _suppressSettings;
	private Task _currentAnalysisTask = Task.CompletedTask;

	public ObservableCollection<IssueItem> Issues { get; } = [];
	public ObservableCollection<ResultItem> Results { get; } = [];
	public IReadOnlyList<ProfileOption> ProfileOptions => AllProfiles;
	public Task CurrentAnalysisTask => _currentAnalysisTask;

	[ObservableProperty]
	public partial bool ExportVmf { get; set; } = true;

	[ObservableProperty]
	public partial bool ExportMap { get; set; }

	[ObservableProperty]
	public partial bool ExportObj { get; set; }

	[ObservableProperty]
	public partial ProfileOption SelectedProfile { get; set; } = AllProfiles[0];

	[ObservableProperty]
	public partial string ScaleText { get; set; } = "1";

	[ObservableProperty]
	public partial string RotationText { get; set; } = "0";

	[ObservableProperty]
	public partial string Wad { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string WallMaterial { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string RoofMaterial { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string CeilingMaterial { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string GroundMaterial { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string SkyMaterial { get; set; } = string.Empty;

	[ObservableProperty]
	public partial bool MaterialsExpanded { get; set; }

	[ObservableProperty]
	public partial bool CompileAfterExport { get; set; }

	[ObservableProperty]
	public partial string ToolsPath { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string GameDirectory { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string MapsDirectory { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string GameCommonDirectory { get; set; } = AppSettings.DefaultGameCommonDirectory();

	[ObservableProperty]
	public partial string GameExecutablePath { get; set; } = string.Empty;

	[ObservableProperty]
	public partial bool RunVisibility { get; set; } = true;

	[ObservableProperty]
	public partial bool RunLighting { get; set; } = true;

	[ObservableProperty]
	public partial string OutputDirectory { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string InputPath { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string InputFileName { get; set; } = "No file selected";

	[ObservableProperty]
	public partial string MapDetails { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string StatusMessage { get; set; } = "Open an OpenStreetMap .osm file to begin.";

	[ObservableProperty]
	public partial bool IsLoading { get; set; }

	[ObservableProperty]
	public partial bool IsAnalyzing { get; set; }

	[ObservableProperty]
	public partial bool IsExporting { get; set; }

	[ObservableProperty]
	public partial bool IsCompiling { get; set; }

	[ObservableProperty]
	public partial double ProgressValue { get; set; }

	[ObservableProperty]
	public partial bool IsProgressIndeterminate { get; set; }

	[ObservableProperty]
	public partial ConversionPreview? Preview { get; set; }

	public bool IsBusy => IsLoading || IsAnalyzing || IsExporting || IsCompiling;
	public bool CanOpen => !IsLoading && !IsExporting && !IsCompiling;
	public bool CanEditSettings => !IsLoading && !IsExporting && !IsCompiling;
	public bool HasMap => _loadedMap is not null;
	public bool ShowNoMap => _loadedMap is null;
	public bool HasSelectedFormat => ExportVmf || ExportMap || ExportObj;
	public bool HasCompileSource => SupportsVmf ? ExportVmf : ExportMap;
	public bool HasPreview => Preview is not null;
	public bool ShowEmptyPreview => Preview is null;
	public bool HasIssues => Issues.Count > 0;
	public bool ShowNoIssues => Issues.Count == 0;
	public bool HasResults => Results.Count > 0;
	public bool ShowNoResults => Results.Count == 0;
	public bool HasOutputDirectory => !string.IsNullOrWhiteSpace(OutputDirectory);
	public bool CanResetOverwriteMemory => _settings.RememberOverwrite.HasValue;
	public bool CanExport => HasMap && !IsBusy && HasSelectedFormat && HasOutputDirectory
		&& (!CompileAfterExport || HasCompileSource)
		&& !_analysisVisibleIssues.Any(issue => issue.Severity == IssueSeverity.Error)
		&& !_exportIssues.Any(issue => issue.Severity == IssueSeverity.Error);

	public string OverwriteMemoryText => _settings.RememberOverwrite switch
	{
		true => "Always overwrite existing files (remembered).",
		false => "Never overwrite existing files; exports are cancelled when files exist (remembered).",
		_ => "Ask every time files already exist."
	};

	public string ProfileDescription => SelectedProfile.Description;
	public bool SupportsVmf => SelectedProfile.Target == MapTarget.Hl2;
	public bool SupportsMap => !SupportsVmf;
	public string ProfileNote => SupportsVmf
		? $"Profile '{SelectedProfile.Name}' is used for VMF and OBJ exports; MAP (Valve 220) is for GoldSrc profiles."
		: $"Profile '{SelectedProfile.Name}' is used for MAP and OBJ exports; VMF is for the hl2 (Source) profile.";
	public string ExportButtonHint => !HasMap
		? "Open an OSM file first."
		: !HasSelectedFormat
			? "Select at least one export format."
			: CompileAfterExport && !HasCompileSource
				? $"Compiling for profile '{SelectedProfile.Name}' requires the {(SupportsVmf ? "VMF" : "MAP")} format."
				: !HasOutputDirectory
					? "Choose an output directory."
					: "Export the selected formats to the output directory.";

	private bool IsObjOnly => !ExportVmf && !ExportMap && ExportObj;

	public MainWindowViewModel(
		IConversionService service,
		ISettingsStore settingsStore,
		IDialogService dialogs,
		TimeSpan? analysisDebounce = null,
		ICompilationService? compiler = null,
		IGameLauncher? gameLauncher = null)
	{
		_service = service ?? throw new ArgumentNullException(nameof(service));
		_compiler = compiler ?? new CompilationService();
		_gameLauncher = gameLauncher ?? new GameLaunchService();
		_settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
		_dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
		_analysisDebounce = analysisDebounce ?? TimeSpan.FromMilliseconds(250);
		_settings = _settingsStore.Load() ?? new AppSettings();

		bool normalized = false;
		_suppressSettings = true;
		try
		{
			ExportVmf = _settings.ExportVmf;
			ExportMap = _settings.ExportMap;
			ExportObj = _settings.ExportObj;
			ScaleText = _settings.ScaleText ?? "1";
			RotationText = _settings.RotationText ?? "0";
			Wad = _settings.Wad ?? string.Empty;
			WallMaterial = _settings.Wall ?? string.Empty;
			RoofMaterial = _settings.Roof ?? string.Empty;
			CeilingMaterial = _settings.Ceiling ?? string.Empty;
			GroundMaterial = _settings.Ground ?? string.Empty;
			SkyMaterial = _settings.Sky ?? string.Empty;
			CompileAfterExport = _settings.CompileAfterExport;
			ToolsPath = _settings.ToolsDirectory ?? string.Empty;
			GameDirectory = _settings.GameDirectory ?? string.Empty;
			MapsDirectory = _settings.MapsDirectory ?? string.Empty;
			GameCommonDirectory = string.IsNullOrWhiteSpace(_settings.GameCommonDirectory)
				? AppSettings.DefaultGameCommonDirectory()
				: _settings.GameCommonDirectory;
			GameExecutablePath = _settings.GameExecutablePath ?? string.Empty;
			RunVisibility = _settings.RunVisibility;
			RunLighting = _settings.RunLighting;
			SelectedProfile = AllProfiles.FirstOrDefault(option => option.Target == _settings.Profile) ?? AllProfiles[0];
			normalized = NormalizeFormatsForProfile(preferPrimary: false);
		}
		finally
		{
			_suppressSettings = false;
		}

		if (normalized)
			SaveSettings();
	}

	/// <summary>Waits for the most recently started analysis (used by tests and callers that need to observe completion).</summary>
	public Task WaitForAnalysisAsync() => _currentAnalysisTask;

	partial void OnExportVmfChanged(bool value)
	{
		if (!_suppressSettings && value && !SupportsVmf)
		{
			ExportVmf = false;
			return;
		}

		OnFormatChanged();
	}

	partial void OnExportMapChanged(bool value)
	{
		if (!_suppressSettings && value && !SupportsMap)
		{
			ExportMap = false;
			return;
		}

		OnFormatChanged();
	}

	partial void OnExportObjChanged(bool value) => OnFormatChanged();

	private void OnFormatChanged()
	{
		SaveSettings();
		if (!_suppressSettings)
			ScheduleAnalysis();
		NotifyState();
	}

	partial void OnSelectedProfileChanged(ProfileOption value)
	{
		OnPropertyChanged(nameof(SupportsVmf));
		OnPropertyChanged(nameof(SupportsMap));
		OnPropertyChanged(nameof(ProfileDescription));
		OnPropertyChanged(nameof(ProfileNote));
		if (_suppressSettings)
			return;

		_suppressSettings = true;
		try
		{
			NormalizeFormatsForProfile(preferPrimary: true);
		}
		finally
		{
			_suppressSettings = false;
		}

		OnSettingChanged();
	}

	/// <summary>
	/// Keeps format choices compatible with the selected engine family: VMF is a Source format (hl2),
	/// while Valve 220 MAP is for GoldSrc profiles. OBJ works with any profile.
	/// </summary>
	private bool NormalizeFormatsForProfile(bool preferPrimary)
	{
		bool changed = false;
		bool replacedIncompatible = false;

		if (SupportsVmf)
		{
			if (ExportMap)
			{
				ExportMap = false;
				changed = true;
				replacedIncompatible = true;
			}

			if (!ExportVmf && (preferPrimary || replacedIncompatible || !ExportObj))
			{
				ExportVmf = true;
				changed = true;
			}
		}
		else
		{
			if (ExportVmf)
			{
				ExportVmf = false;
				changed = true;
				replacedIncompatible = true;
			}

			if (!ExportMap && (preferPrimary || replacedIncompatible || !ExportObj))
			{
				ExportMap = true;
				changed = true;
			}
		}

		return changed;
	}

	partial void OnScaleTextChanged(string value) => OnSettingChanged();
	partial void OnRotationTextChanged(string value) => OnSettingChanged();
	partial void OnWadChanged(string value) => OnSettingChanged();
	partial void OnWallMaterialChanged(string value) => OnSettingChanged();
	partial void OnRoofMaterialChanged(string value) => OnSettingChanged();
	partial void OnCeilingMaterialChanged(string value) => OnSettingChanged();
	partial void OnGroundMaterialChanged(string value) => OnSettingChanged();
	partial void OnSkyMaterialChanged(string value) => OnSettingChanged();
	partial void OnCompileAfterExportChanged(bool value) => OnCompileSettingChanged();
	partial void OnToolsPathChanged(string value) => OnCompileSettingChanged();
	partial void OnGameDirectoryChanged(string value) => OnCompileSettingChanged();
	partial void OnMapsDirectoryChanged(string value) => OnCompileSettingChanged();
	partial void OnGameCommonDirectoryChanged(string value) => SaveSettings();
	partial void OnGameExecutablePathChanged(string value) => SaveSettings();
	partial void OnRunVisibilityChanged(bool value) => OnCompileSettingChanged();
	partial void OnRunLightingChanged(bool value) => OnCompileSettingChanged();

	private void OnCompileSettingChanged()
	{
		if (_suppressSettings)
			return;

		SaveSettings();
		_compileIssues = [];
		RebuildIssues();
	}

	private void OnSettingChanged()
	{
		SaveSettings();
		if (!_suppressSettings)
			ScheduleAnalysis();
		NotifyState();
	}

	partial void OnOutputDirectoryChanged(string value) => NotifyState();
	partial void OnPreviewChanged(ConversionPreview? value)
	{
		OnPropertyChanged(nameof(HasPreview));
		OnPropertyChanged(nameof(ShowEmptyPreview));
	}

	partial void OnIsLoadingChanged(bool value) => NotifyState();
	partial void OnIsAnalyzingChanged(bool value) => NotifyState();
	partial void OnIsExportingChanged(bool value) => NotifyState();
	partial void OnIsCompilingChanged(bool value) => NotifyState();

	private void SaveSettings()
	{
		if (_suppressSettings)
			return;

		_settings.Profile = SelectedProfile.Target;
		_settings.ExportVmf = ExportVmf;
		_settings.ExportMap = ExportMap;
		_settings.ExportObj = ExportObj;
		_settings.ScaleText = ScaleText ?? string.Empty;
		_settings.RotationText = RotationText ?? string.Empty;
		_settings.Wad = NormalizeOptional(Wad);
		_settings.Wall = NormalizeOptional(WallMaterial);
		_settings.Roof = NormalizeOptional(RoofMaterial);
		_settings.Ceiling = NormalizeOptional(CeilingMaterial);
		_settings.Ground = NormalizeOptional(GroundMaterial);
		_settings.Sky = NormalizeOptional(SkyMaterial);
		_settings.CompileAfterExport = CompileAfterExport;
		_settings.ToolsDirectory = NormalizeOptional(ToolsPath);
		_settings.GameDirectory = NormalizeOptional(GameDirectory);
		_settings.MapsDirectory = NormalizeOptional(MapsDirectory);
		_settings.GameCommonDirectory = string.IsNullOrWhiteSpace(GameCommonDirectory)
			? AppSettings.DefaultGameCommonDirectory()
			: GameCommonDirectory.Trim();
		_settings.GameExecutablePath = NormalizeOptional(GameExecutablePath);
		_settings.RunVisibility = RunVisibility;
		_settings.RunLighting = RunLighting;
		_settingsStore.Save(_settings);
	}

	private static string? NormalizeOptional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

	[RelayCommand]
	private async Task OpenFileAsync()
	{
		if (IsLoading || IsExporting || IsCompiling)
			return;

		string? path;
		try
		{
			path = await _dialogs.PickOpenFileAsync();
		}
		catch (Exception ex)
		{
			AddUiError("dialog.failed", $"Could not open the file picker: {ex.Message}");
			return;
		}

		if (string.IsNullOrWhiteSpace(path))
			return;

		await LoadFileAsync(path);
	}

	private async Task LoadFileAsync(string path)
	{
		CancelAnalysis();
		_loadCts?.Cancel();
		_loadCts = null;

		_loadedMap = null;
		OnPropertyChanged(nameof(HasMap));
		_analysisVisibleIssues = [];
		_exportIssues = [];
		Results.Clear();
		OnResultsChanged();
		RebuildIssues();
		Preview = null;

		InputPath = path;
		InputFileName = Path.GetFileName(path);
		MapDetails = string.Empty;
		try
		{
			OutputDirectory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? string.Empty;
		}
		catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
		{
			OutputDirectory = string.Empty;
		}

		var cts = new CancellationTokenSource();
		_loadCts = cts;
		IsLoading = true;
		IsProgressIndeterminate = true;
		ProgressValue = 0;
		StatusMessage = $"Loading {InputFileName}...";
		NotifyState();

		LoadedMap? loaded = null;
		int progressFinished = 0;
		try
		{
			var progress = new Progress<ConversionProgress>(p =>
			{
				if (Volatile.Read(ref progressFinished) == 0
					&& !cts.IsCancellationRequested
					&& ReferenceEquals(_loadCts, cts))
					OnProgress(p);
			});
			loaded = await Task.Run(() => _service.Load(path, cts.Token, progress), cts.Token);
			Interlocked.Exchange(ref progressFinished, 1);
		}
		catch (OperationCanceledException)
		{
			StatusMessage = "Loading cancelled.";
			return;
		}
		catch (Exception ex)
		{
			AddUiError("load.failed", $"Could not load map: {ex.Message}");
			StatusMessage = $"Could not load map: {ex.Message}";
			return;
		}
		finally
		{
			Interlocked.Exchange(ref progressFinished, 1);
			if (ReferenceEquals(_loadCts, cts))
				_loadCts = null;
			cts.Dispose();
			IsLoading = false;
			IsProgressIndeterminate = false;
			NotifyState();
		}

		_loadedMap = loaded;
		ProgressValue = 100.0;
		IsProgressIndeterminate = false;
		OnPropertyChanged(nameof(HasMap));
		MapDetails = BuildMapDetails(loaded);
		NotifyState();

		await StartAnalysisAsync(useDebounce: false);
	}

	/// <summary>Schedules analysis after a short debounce, cancelling any analysis already in flight.</summary>
	private void ScheduleAnalysis()
	{
		if (_loadedMap is null)
			return;
		_ = StartAnalysisAsync(useDebounce: true);
	}

	private Task StartAnalysisAsync(bool useDebounce)
	{
		if (_loadedMap is null)
			return Task.CompletedTask;

		CancelAnalysis();
		var cts = new CancellationTokenSource();
		_analysisCts = cts;
		int sequence = ++_analysisVersion;
		_exportIssues = [];
		_compileIssues = [];
		RebuildIssues();

		IsAnalyzing = true;
		IsProgressIndeterminate = true;
		ProgressValue = 0;
		StatusMessage = "Analyzing map...";
		NotifyState();

		Task task = RunAnalysisAsync(sequence, cts, useDebounce);
		_currentAnalysisTask = task;
		return task;
	}

	private async Task RunAnalysisAsync(int sequence, CancellationTokenSource cts, bool useDebounce)
	{
		int progressFinished = 0;
		try
		{
			if (useDebounce && _analysisDebounce > TimeSpan.Zero)
				await Task.Delay(_analysisDebounce, cts.Token);
			cts.Token.ThrowIfCancellationRequested();

			MapOptions options = BuildOptions();
			LoadedMap map = _loadedMap ?? throw new InvalidOperationException("No map is loaded.");
			var progress = new Progress<ConversionProgress>(p =>
			{
				if (Volatile.Read(ref progressFinished) == 0
					&& !cts.IsCancellationRequested
					&& sequence == _analysisVersion && IsAnalyzing)
					OnProgress(p);
			});
			ConversionAnalysis analysis = await Task.Run(
				() => _service.Analyze(map, options, cts.Token, progress),
				cts.Token);

			if (sequence != _analysisVersion)
				return;

			Interlocked.Exchange(ref progressFinished, 1);
			ApplyAnalysis(analysis);
		}
		catch (OperationCanceledException)
		{
			// A newer analysis replaced this one.
		}
		catch (Exception ex)
		{
			if (sequence == _analysisVersion)
				HandleAnalysisFailure(ex);
		}
		finally
		{
			Interlocked.Exchange(ref progressFinished, 1);
			cts.Dispose();
			if (sequence == _analysisVersion)
			{
				_analysisCts = null;
				IsAnalyzing = false;
				IsProgressIndeterminate = false;
				NotifyState();
			}
		}
	}

	private void ApplyAnalysis(ConversionAnalysis analysis)
	{
		_analysisVisibleIssues = analysis.Issues.Where(IsIssueRelevant).ToList();
		Preview = analysis.Preview;
		RebuildIssues();
		ProgressValue = 100.0;
		IsProgressIndeterminate = false;

		int errors = _analysisVisibleIssues.Count(issue => issue.Severity == IssueSeverity.Error);
		int warnings = _analysisVisibleIssues.Count(issue => issue.Severity == IssueSeverity.Warning);
		StatusMessage = errors > 0
			? $"Analysis found {errors} error{(errors == 1 ? string.Empty : "s")}. Fix {(errors == 1 ? "it" : "them")} before exporting."
			: !HasSelectedFormat
				? "Select at least one export format."
				: !HasOutputDirectory
					? "Choose an output directory."
					: warnings > 0
						? $"Ready to export ({warnings} warning{(warnings == 1 ? string.Empty : "s")})."
						: "Ready to export.";
		NotifyState();
	}

	private void HandleAnalysisFailure(Exception ex)
	{
		_analysisVisibleIssues = [];
		_exportIssues = [new ConversionIssue(IssueSeverity.Error, "analysis.failed", $"Analysis failed: {ex.Message}", Field: "scale")];
		Preview = null;
		RebuildIssues();
		StatusMessage = $"Analysis failed: {ex.Message}";
		NotifyState();
	}

	private bool IsIssueRelevant(ConversionIssue issue)
	{
		if (IsObjOnly && issue.Code is "world.limit" or "materials.invalid")
			return false;
		return true;
	}

	private MapOptions BuildOptions()
	{
		bool objOnly = IsObjOnly;
		return new MapOptions
		{
			Scale = ParseNumber(ScaleText),
			RotationDegrees = ParseNumber(RotationText),
			Target = SelectedProfile.Target,
			Wad = objOnly ? null : NormalizeOptional(Wad),
			Materials = new MaterialOverrides
			{
				Wall = NormalizeOptional(WallMaterial),
				Roof = NormalizeOptional(RoofMaterial),
				Ceiling = NormalizeOptional(CeilingMaterial),
				Ground = NormalizeOptional(GroundMaterial),
				Sky = NormalizeOptional(SkyMaterial)
			}
		};
	}

	private static double ParseNumber(string? text)
	{
		if (string.IsNullOrWhiteSpace(text))
			return double.NaN;
		return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
			? value
			: double.NaN;
	}

	[RelayCommand]
	private async Task BrowseOutputDirectoryAsync()
	{
		if (IsExporting || IsCompiling)
			return;

		try
		{
			string? directory = await _dialogs.PickDirectoryAsync(OutputDirectory);
			if (!string.IsNullOrWhiteSpace(directory))
			{
				OutputDirectory = directory;
				StatusMessage = $"Output directory set to {directory}.";
			}
		}
		catch (Exception ex)
		{
			AddUiError("dialog.failed", $"Could not open the folder picker: {ex.Message}");
		}
	}

	[RelayCommand]
	private Task BrowseToolsDirectoryAsync() => BrowseDirectoryAsync(
		ToolsPath, "Compiler tools directory", value => ToolsPath = value);

	[RelayCommand]
	private Task BrowseGameDirectoryAsync() => BrowseDirectoryAsync(
		GameDirectory, "Game directory", value => GameDirectory = value);

	[RelayCommand]
	private Task BrowseMapsDirectoryAsync() => BrowseDirectoryAsync(
		MapsDirectory, "Maps output directory", value => MapsDirectory = value);

	[RelayCommand]
	private Task BrowseGameCommonDirectoryAsync() => BrowseDirectoryAsync(
		GameCommonDirectory, "Steam common directory", value => GameCommonDirectory = value);

	private async Task BrowseDirectoryAsync(string currentDirectory, string settingName, Action<string> apply)
	{
		if (IsExporting || IsCompiling)
			return;

		try
		{
			string? directory = await _dialogs.PickDirectoryAsync(currentDirectory);
			if (!string.IsNullOrWhiteSpace(directory))
			{
				apply(directory);
				StatusMessage = $"{settingName} set to {directory}.";
			}
		}
		catch (Exception ex)
		{
			AddUiError("dialog.failed", $"Could not open the folder picker: {ex.Message}");
		}
	}

	[RelayCommand]
	private async Task ExportAsync()
	{
		if (!CanExport || _loadedMap is null)
			return;

		string outputDirectory;
		try
		{
			outputDirectory = Path.GetFullPath(OutputDirectory.Trim());
		}
		catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
		{
			AddUiError("output.invalid", $"Invalid output directory '{OutputDirectory}': {ex.Message}");
			return;
		}

		MapOptions options = BuildOptions();
		List<ConversionJob> jobs = BuildJobs(outputDirectory, options);
		if (jobs.Count == 0)
		{
			StatusMessage = "Select at least one export format.";
			return;
		}

		CompilationPlan? compilePlan = null;
		if (CompileAfterExport)
		{
			if (!HasCompileSource)
			{
				_compileIssues =
				[
					new ConversionIssue(IssueSeverity.Error, "compile.source-format",
						$"Compiling for profile '{SelectedProfile.Name}' requires the {(SupportsVmf ? "VMF" : "MAP")} format to be selected.")
				];
				RebuildIssues();
				StatusMessage = "Compile setup failed. Check the issues panel for details.";
				return;
			}

			string sourceStem = Path.GetFileNameWithoutExtension(InputPath);
			string compileSourcePath = Path.Combine(outputDirectory, sourceStem + (SupportsVmf ? ".vmf" : ".map"));
			var compileOptions = new CompileOptions
			{
				ToolsDirectory = NormalizeOptional(ToolsPath),
				GameDirectory = NormalizeOptional(GameDirectory),
				MapsDirectory = NormalizeOptional(MapsDirectory),
				RunVisibility = RunVisibility,
				RunLighting = RunLighting
			};
			CompilePlanResult planResult = _compiler.Plan(options, compileSourcePath, compileOptions);
			if (planResult.Plan is null)
			{
				_compileIssues = planResult.Issues.ToList();
				RebuildIssues();
				StatusMessage = "Compile setup failed. Check the issues panel for details.";
				return;
			}

			compilePlan = planResult.Plan;
		}

		var existingFiles = new List<string>();
		foreach (ConversionJob job in jobs)
		{
			if (File.Exists(job.OutputPath))
				existingFiles.Add(job.OutputPath);
			if (job.Format == ExportFormat.Obj)
			{
				string mtlPath = Path.ChangeExtension(job.OutputPath, ".mtl");
				if (File.Exists(mtlPath))
					existingFiles.Add(mtlPath);
			}
		}

		if (compilePlan is not null && File.Exists(compilePlan.OutputBspPath))
			existingFiles.Add(compilePlan.OutputBspPath);

		if (existingFiles.Count > 0)
		{
			bool? remembered = _settings.RememberOverwrite;
			if (remembered == false)
			{
				StatusMessage = "Export cancelled: existing files were kept. Reset the remembered overwrite choice in Settings to be asked again.";
				NotifyState();
				return;
			}

			if (remembered is null)
			{
				string message = existingFiles.Count == 1
					? $"The file already exists:\n{existingFiles[0]}"
					: $"These files already exist:\n{string.Join("\n", existingFiles)}";
				OverwriteDecision decision;
				try
				{
					decision = await _dialogs.ConfirmOverwriteAsync(message);
				}
				catch (Exception ex)
				{
					StatusMessage = $"Could not show the overwrite prompt: {ex.Message}";
					NotifyState();
					return;
				}

				if (decision.Remember)
				{
					_settings.RememberOverwrite = decision.Proceed;
					SaveSettings();
					OnPropertyChanged(nameof(OverwriteMemoryText));
					OnPropertyChanged(nameof(CanResetOverwriteMemory));
				}

				if (!decision.Proceed)
				{
					StatusMessage = "Export cancelled: existing files were kept.";
					NotifyState();
					return;
				}
			}
		}

		_exportIssues = [];
		_compileIssues = [];
		Results.Clear();
		OnResultsChanged();
		RebuildIssues();

		int sequence = ++_exportVersion;
		var cts = new CancellationTokenSource();
		_exportCts = cts;
		IsExporting = true;
		IsProgressIndeterminate = true;
		ProgressValue = 0;
		StatusMessage = "Exporting...";
		NotifyState();

		int progressFinished = 0;
		int compileProgressFinished = 0;
		try
		{
			var progress = new Progress<ConversionProgress>(p =>
			{
				if (Volatile.Read(ref progressFinished) == 0
					&& !cts.IsCancellationRequested
					&& sequence == _exportVersion && IsExporting)
					OnProgress(p);
			});
			var request = new ConversionRequest(jobs, OverwriteExisting: true);
			ConversionResult result = await Task.Run(
				() => _service.Convert(_loadedMap, request, cts.Token, progress),
				cts.Token);
			Interlocked.Exchange(ref progressFinished, 1);

			if (sequence != _exportVersion || cts.IsCancellationRequested)
			{
				StatusMessage = "Export cancelled.";
				return;
			}

			ProgressValue = 100.0;
			IsProgressIndeterminate = false;
			foreach (ConversionFileResult file in result.Files)
				Results.Add(CreateResultItem(file));
			OnResultsChanged();
			_exportIssues = result.Issues.ToList();
			RebuildIssues();

			if (!result.Succeeded)
			{
				StatusMessage = "Export failed. Check the issues panel for details.";
				return;
			}

			StatusMessage = $"Exported {result.Files.Count} file{(result.Files.Count == 1 ? string.Empty : "s")} to {outputDirectory}.";
			if (compilePlan is null)
				return;

			IsCompiling = true;
			IsProgressIndeterminate = true;
			ProgressValue = 0;
			NotifyState();
			StatusMessage = $"Compiling {Path.GetFileName(compilePlan.SourcePath)} with {compilePlan.ToolchainName}...";
			var compileProgress = new Progress<ConversionProgress>(p =>
			{
				if (Volatile.Read(ref compileProgressFinished) == 0
					&& !cts.IsCancellationRequested
					&& sequence == _exportVersion && IsCompiling)
					OnProgress(p);
			});
			CompilationResult compileResult = await Task.Run(
				() => _compiler.Compile(compilePlan, cts.Token, compileProgress),
				cts.Token);
			Interlocked.Exchange(ref compileProgressFinished, 1);

			if (sequence != _exportVersion || cts.IsCancellationRequested)
			{
				StatusMessage = "Compilation cancelled.";
				return;
			}

			ProgressValue = 100.0;
			IsProgressIndeterminate = false;
			if (compileResult.Succeeded && compileResult.OutputPath is not null)
			{
				int ranStages = compileResult.Stages.Count(stage => !stage.Skipped);
				Results.Add(new ResultItem
				{
					FormatLabel = "BSP",
					Summary = $"{compilePlan.ToolchainName} ({compilePlan.Profile.Name}) — {ranStages} stage{(ranStages == 1 ? string.Empty : "s")}",
					Path = compileResult.OutputPath,
					IsBsp = true,
					Target = compilePlan.Target
				});
				OnResultsChanged();
				StatusMessage = $"Exported {result.Files.Count} file{(result.Files.Count == 1 ? string.Empty : "s")} and compiled {Path.GetFileName(compileResult.OutputPath)} with {compilePlan.ToolchainName}.";
			}
			else
			{
				_compileIssues = compileResult.Issues.ToList();
				if (_compileIssues.All(issue => issue.Severity != IssueSeverity.Error))
					_compileIssues.Add(new ConversionIssue(IssueSeverity.Error, "compile.failed", "Compilation failed without producing a BSP file."));
				RebuildIssues();
				StatusMessage = "Compilation failed. Check the issues panel for details.";
			}
		}
		catch (OperationCanceledException)
		{
			StatusMessage = IsCompiling ? "Compilation cancelled." : "Export cancelled.";
		}
		catch (Exception ex)
		{
			if (IsCompiling)
			{
				_compileIssues.Add(new ConversionIssue(IssueSeverity.Error, "compile.failed", $"Compilation failed: {ex.Message}", Field: "outputPath"));
				RebuildIssues();
				StatusMessage = $"Compilation failed: {ex.Message}";
			}
			else
			{
				_exportIssues.Add(new ConversionIssue(IssueSeverity.Error, "export.failed", $"Export failed: {ex.Message}", Field: "outputPath"));
				RebuildIssues();
				StatusMessage = $"Export failed: {ex.Message}";
			}
		}
		finally
		{
			Interlocked.Exchange(ref progressFinished, 1);
			Interlocked.Exchange(ref compileProgressFinished, 1);
			if (sequence == _exportVersion)
			{
				_exportCts = null;
				IsExporting = false;
				IsCompiling = false;
				IsProgressIndeterminate = false;
				NotifyState();
			}
			cts.Dispose();
		}
	}

	private List<ConversionJob> BuildJobs(string outputDirectory, MapOptions options)
	{
		var jobs = new List<ConversionJob>();
		string stem = Path.GetFileNameWithoutExtension(InputPath);
		if (ExportVmf)
			jobs.Add(new ConversionJob(ExportFormat.Vmf, options, Path.Combine(outputDirectory, stem + ".vmf")));
		if (ExportMap)
			jobs.Add(new ConversionJob(ExportFormat.Map, options, Path.Combine(outputDirectory, stem + ".map")));
		if (ExportObj)
			jobs.Add(new ConversionJob(ExportFormat.Obj, options, Path.Combine(outputDirectory, stem + ".obj")));
		return jobs;
	}

	private ResultItem CreateResultItem(ConversionFileResult file)
	{
		(string label, ExportFormat format) = file.Format switch
		{
			ExportFormat.Vmf => ("VMF", ExportFormat.Vmf),
			ExportFormat.Map => ("MAP", ExportFormat.Map),
			_ => ("OBJ", ExportFormat.Obj)
		};
		return new ResultItem
		{
			Format = format,
			FormatLabel = label,
			Summary = file.Summary,
			Path = file.Path
		};
	}

	[RelayCommand]
	private void CancelActive()
	{
		if (IsLoading)
		{
			StatusMessage = "Cancelling loading...";
			_loadCts?.Cancel();
			return;
		}

		if (IsCompiling)
		{
			StatusMessage = "Cancelling compilation...";
			_exportCts?.Cancel();
			return;
		}

		if (IsExporting)
		{
			StatusMessage = "Cancelling export...";
			_exportCts?.Cancel();
			return;
		}

		if (IsAnalyzing)
		{
			CancelAnalysis();
			StatusMessage = "Analysis cancelled.";
			NotifyState();
		}
	}

	[RelayCommand]
	private void ResetRememberedOverwrite()
	{
		if (!_settings.RememberOverwrite.HasValue)
			return;

		_settings.RememberOverwrite = null;
		SaveSettings();
		OnPropertyChanged(nameof(OverwriteMemoryText));
		OnPropertyChanged(nameof(CanResetOverwriteMemory));
		StatusMessage = "Overwrite prompt reset: you will be asked again when files already exist.";
		NotifyState();
	}

	private void ApplySuggestedScale(double scale)
	{
		string text = scale.ToString("0.###", CultureInfo.InvariantCulture);
		ScaleText = text;
		StatusMessage = $"Scale set to {text}. Checking map limits...";
	}

	private void CancelAnalysis()
	{
		_analysisVersion++;
		_analysisCts?.Cancel();
		_analysisCts = null;
		if (IsAnalyzing)
		{
			IsAnalyzing = false;
			IsProgressIndeterminate = false;
		}
	}

	private void OnProgress(ConversionProgress progress)
	{
		StatusMessage = progress.Message;
		if (progress.Percent is double percent)
		{
			ProgressValue = percent;
			IsProgressIndeterminate = false;
		}
		else
		{
			IsProgressIndeterminate = true;
		}
	}

	private void RebuildIssues()
	{
		Issues.Clear();
		foreach (ConversionIssue issue in _analysisVisibleIssues.Concat(_exportIssues).Concat(_compileIssues))
			Issues.Add(CreateIssueItem(issue));
		OnPropertyChanged(nameof(HasIssues));
		OnPropertyChanged(nameof(ShowNoIssues));
		NotifyState();
	}

	private IssueItem CreateIssueItem(ConversionIssue issue)
	{
		IRelayCommand? command = null;
		if (issue.SuggestedScale is double suggested)
		{
			double scale = suggested;
			command = new RelayCommand(() => ApplySuggestedScale(scale));
		}

		return new IssueItem
		{
			Severity = issue.Severity,
			Code = issue.Code,
			Message = issue.Message,
			SuggestedScale = issue.SuggestedScale,
			ApplySuggestedScaleCommand = command
		};
	}

	private void AddUiError(string code, string message)
	{
		_exportIssues.Add(new ConversionIssue(IssueSeverity.Error, code, message));
		RebuildIssues();
		StatusMessage = message;
		NotifyState();
	}

	private void OnResultsChanged()
	{
		OnPropertyChanged(nameof(HasResults));
		OnPropertyChanged(nameof(ShowNoResults));
		OnPropertyChanged(nameof(HasCompiledMap));
		OnPropertyChanged(nameof(LaunchButtonHint));
		NotifyState();
	}

	private void NotifyState()
	{
		OnPropertyChanged(nameof(IsBusy));
		OnPropertyChanged(nameof(CanOpen));
		OnPropertyChanged(nameof(CanEditSettings));
		OnPropertyChanged(nameof(HasMap));
		OnPropertyChanged(nameof(ShowNoMap));
		OnPropertyChanged(nameof(HasSelectedFormat));
		OnPropertyChanged(nameof(HasCompileSource));
		OnPropertyChanged(nameof(HasPreview));
		OnPropertyChanged(nameof(ShowEmptyPreview));
		OnPropertyChanged(nameof(HasOutputDirectory));
		OnPropertyChanged(nameof(CanExport));
		OnPropertyChanged(nameof(CanResetOverwriteMemory));
		OnPropertyChanged(nameof(OverwriteMemoryText));
		OnPropertyChanged(nameof(ExportButtonHint));
	}

	private static string BuildMapDetails(LoadedMap loaded)
	{
		OsmMap map = loaded.Map;
		GeoBounds bounds = map.Bounds;
		string details = string.Create(CultureInfo.InvariantCulture,
			$"OSM v{map.Version}\nLat {bounds.MinLat:0.######} .. {bounds.MaxLat:0.000000}\nLon {bounds.MinLon:0.000000} .. {bounds.MaxLon:0.000000}\nNodes: {map.Nodes.Count:N0}\nBuildings: {map.Buildings.Count:N0}");
		if (map.SkippedBuildings > 0)
			details += $"\nSkipped buildings: {map.SkippedBuildings}";
		if (map.BoundsDerivedFromNodes)
			details += "\nBounds derived from nodes";
		return details;
	}
}
