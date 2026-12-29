using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Osm2ValveMaps.Core;
using Osm2ValveMaps.Core.Acquisition;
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
	private IDataAcquisitionService? _dataService;

	private LoadedMap? _loadedMap;
	private LoadedMap? _baseLoadedMap;
	private CancellationTokenSource? _overtureCts;
	private CancellationTokenSource? _loadCts;
	private CancellationTokenSource? _analysisCts;
	private CancellationTokenSource? _exportCts;
	private int _analysisVersion;
	private int _exportVersion;
	private List<ConversionIssue> _analysisVisibleIssues = [];
	private List<ConversionIssue> _exportIssues = [];
	private List<ConversionIssue> _compileIssues = [];
	private bool _suppressSettings;
	private bool _syncingLayers;
	private bool _layersReady;
	private Task _currentAnalysisTask = Task.CompletedTask;

	public ObservableCollection<LayerToggleItem> LayerToggles { get; } = [];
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
	public partial bool ImportRoads { get; set; } = true;

	[ObservableProperty]
	public partial bool ImportVegetation { get; set; } = true;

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
	public partial string RoadMaterial { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string WaterMaterial { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string GrassMaterial { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string RailBedMaterial { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string RailSteelMaterial { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string FenceMaterial { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string RouteMaterial { get; set; } = string.Empty;

	[ObservableProperty]
	public partial bool MaterialsExpanded { get; set; }

	[ObservableProperty]
	public partial bool CompileAfterExport { get; set; }

	[ObservableProperty]
	public partial bool TileEnabled { get; set; }

	[ObservableProperty]
	public partial string TileMaxFacesText { get; set; } = "4000";

	[ObservableProperty]
	public partial bool LinkCampaign { get; set; }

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
	public partial string CompileThreadsText { get; set; } = string.Empty;

	[ObservableProperty]
	public partial bool SuppressConsole { get; set; } = true;

	[ObservableProperty]
	public partial bool FastVis { get; set; }

	[ObservableProperty]
	public partial bool FastRad { get; set; }

	[ObservableProperty]
	public partial string VisMaxDistanceText { get; set; } = string.Empty;

	[ObservableProperty]
	public partial bool LowMemoryRad { get; set; }

	[ObservableProperty]
	public partial string TexDataKbText { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string LightDataKbText { get; set; } = string.Empty;

	[ObservableProperty]
	public partial bool OnlyEntities { get; set; }

	[ObservableProperty]
	public partial bool IncrementalRad { get; set; }

	[ObservableProperty]
	public partial string OutputDirectory { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string InputPath { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string InputFileName { get; set; } = "No file selected";

	[ObservableProperty]
	public partial string OverturePath { get; set; } = string.Empty;

	[ObservableProperty]
	public partial bool AddOvertureBuildings { get; set; } = true;

	public bool HasOverture => !string.IsNullOrWhiteSpace(OverturePath);

	public string OvertureFileName => HasOverture
		? Path.GetFileName(OverturePath.Trim())
		: "No Overture file selected";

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

	[ObservableProperty]
	public partial bool Is3DPreview { get; set; }

	public bool Is2DPreview => !Is3DPreview;

	partial void OnIs3DPreviewChanged(bool value)
	{
		OnPropertyChanged(nameof(Is2DPreview));
		OnPropertyChanged(nameof(Show2DLegend));
		OnPropertyChanged(nameof(Show3DLegend));
	}

	public bool Show2DLegend => !Is3DPreview;
	public bool Show3DLegend => Is3DPreview;

	public bool IsBusy => IsLoading || IsAnalyzing || IsExporting || IsCompiling;
	public bool CanOpen => !IsLoading && !IsExporting && !IsCompiling;
	public bool CanEditSettings => !IsLoading && !IsExporting && !IsCompiling;
	public bool CanEditOverture => !IsLoading && !IsExporting && !IsCompiling;
	public bool CanDownloadData => !IsBusy;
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
	public bool CanLinkCampaign => TileEnabled && SupportsMap;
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
		IGameLauncher? gameLauncher = null,
		IDataAcquisitionService? dataService = null)
	{
		_service = service ?? throw new ArgumentNullException(nameof(service));
		_compiler = compiler ?? new CompilationService();
		_gameLauncher = gameLauncher ?? new GameLaunchService();
		_dataService = dataService;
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
			ImportRoads = _settings.ImportRoads;
			ImportVegetation = _settings.ImportVegetation;
			OsmLayerSet initialLayers = new OsmLayerSet(_settings.LayersMask);
			if (!_settings.ImportRoads)
				initialLayers = initialLayers.With(OsmLayer.Roads, false);
			if (!_settings.ImportVegetation)
				initialLayers = initialLayers.With(OsmLayer.Trees, false).With(OsmLayer.Vegetation, false).With(OsmLayer.Grass, false);
			foreach (OsmLayer layer in OsmLayers.AllInOrder)
				LayerToggles.Add(new LayerToggleItem(layer, OsmLayers.DisplayName(layer), initialLayers.Contains(layer), OnLayerToggleChanged));
			ImportRoads = initialLayers.Contains(OsmLayer.Roads);
			ImportVegetation = initialLayers.Contains(OsmLayer.Trees) || initialLayers.Contains(OsmLayer.Vegetation) || initialLayers.Contains(OsmLayer.Grass);
			_layersReady = true;
			ScaleText = _settings.ScaleText ?? "1";
			RotationText = _settings.RotationText ?? "0";
			Wad = _settings.Wad ?? string.Empty;
			WallMaterial = _settings.Wall ?? string.Empty;
			RoofMaterial = _settings.Roof ?? string.Empty;
			CeilingMaterial = _settings.Ceiling ?? string.Empty;
			GroundMaterial = _settings.Ground ?? string.Empty;
			SkyMaterial = _settings.Sky ?? string.Empty;
			RoadMaterial = _settings.Road ?? string.Empty;
			WaterMaterial = _settings.Water ?? string.Empty;
			GrassMaterial = _settings.Grass ?? string.Empty;
			RailBedMaterial = _settings.RailBed ?? string.Empty;
			RailSteelMaterial = _settings.RailSteel ?? string.Empty;
			FenceMaterial = _settings.Fence ?? string.Empty;
			RouteMaterial = _settings.Route ?? string.Empty;
			CompileAfterExport = _settings.CompileAfterExport;
			TileEnabled = _settings.TileEnabled;
			TileMaxFacesText = _settings.TileMaxFacesText ?? "4000";
			LinkCampaign = _settings.LinkCampaign;
			ToolsPath = _settings.ToolsDirectory ?? string.Empty;
			GameDirectory = _settings.GameDirectory ?? string.Empty;
			MapsDirectory = _settings.MapsDirectory ?? string.Empty;
			GameCommonDirectory = string.IsNullOrWhiteSpace(_settings.GameCommonDirectory)
				? AppSettings.DefaultGameCommonDirectory()
				: _settings.GameCommonDirectory;
			GameExecutablePath = _settings.GameExecutablePath ?? string.Empty;
			RunVisibility = _settings.RunVisibility;
			RunLighting = _settings.RunLighting;
			CompileThreadsText = _settings.CompileThreadsText ?? string.Empty;
			SuppressConsole = _settings.SuppressConsole;
			FastVis = _settings.FastVis;
			FastRad = _settings.FastRad;
			VisMaxDistanceText = _settings.VisMaxDistanceText ?? string.Empty;
			LowMemoryRad = _settings.LowMemoryRad;
			TexDataKbText = _settings.TexDataKbText ?? string.Empty;
			LightDataKbText = _settings.LightDataKbText ?? string.Empty;
			OnlyEntities = _settings.OnlyEntities;
			IncrementalRad = _settings.IncrementalRad;
			OverturePath = _settings.OverturePath ?? string.Empty;
			AddOvertureBuildings = _settings.AddOvertureBuildings;
			SelectedProfile = AllProfiles.FirstOrDefault(option => option.Target == _settings.Profile) ?? AllProfiles[0];
			normalized = NormalizeFormatsForProfile(preferPrimary: false);
			if (LinkCampaign && (!TileEnabled || !SupportsMap))
			{
				LinkCampaign = false;
				normalized = true;
			}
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
	partial void OnImportRoadsChanged(bool value)
	{
		if (!_syncingLayers && _layersReady)
		{
			_syncingLayers = true;
			try
			{
				if (LayerItem(OsmLayer.Roads) is LayerToggleItem roads)
					roads.IsChecked = value;
			}
			finally
			{
				_syncingLayers = false;
			}
		}
		OnSettingChanged();
	}

	partial void OnImportVegetationChanged(bool value)
	{
		if (!_syncingLayers && _layersReady)
		{
			_syncingLayers = true;
			try
			{
				foreach (OsmLayer layer in new[] { OsmLayer.Trees, OsmLayer.Vegetation, OsmLayer.Grass })
				{
					if (LayerItem(layer) is LayerToggleItem item)
						item.IsChecked = value;
				}
			}
			finally
			{
				_syncingLayers = false;
			}
		}
		OnSettingChanged();
	}

	private LayerToggleItem? LayerItem(OsmLayer layer) => LayerToggles.FirstOrDefault(item => item.Layer == layer);

	/// <summary>Current layer selection folded from the toggle items (buildings are always imported).</summary>
	public OsmLayerSet CurrentLayers()
	{
		OsmLayerSet set = OsmLayerSet.None;
		foreach (LayerToggleItem item in LayerToggles)
			set = set.With(item.Layer, item.IsChecked);
		return set;
	}

	private void OnLayerToggleChanged(LayerToggleItem item)
	{
		if (!_layersReady || _syncingLayers)
			return;

		_syncingLayers = true;
		try
		{
			ImportRoads = LayerItem(OsmLayer.Roads)?.IsChecked ?? ImportRoads;
			ImportVegetation = (LayerItem(OsmLayer.Trees)?.IsChecked ?? false)
				|| (LayerItem(OsmLayer.Vegetation)?.IsChecked ?? false)
				|| (LayerItem(OsmLayer.Grass)?.IsChecked ?? false);
		}
		finally
		{
			_syncingLayers = false;
		}

		SaveSettings();
		if (!_suppressSettings)
			ScheduleAnalysis();
		NotifyState();
	}

	[RelayCommand]
	private void SelectAllLayers() => SetAllLayers(true);

	[RelayCommand]
	private void SelectNoLayers() => SetAllLayers(false);

	private void SetAllLayers(bool enabled)
	{
		if (!_layersReady)
			return;

		_syncingLayers = true;
		try
		{
			foreach (LayerToggleItem item in LayerToggles)
				item.IsChecked = enabled;
			ImportRoads = enabled;
			ImportVegetation = enabled;
		}
		finally
		{
			_syncingLayers = false;
		}

		SaveSettings();
		if (!_suppressSettings)
			ScheduleAnalysis();
		NotifyState();
	}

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
		OnPropertyChanged(nameof(CanLinkCampaign));
		if (_suppressSettings)
			return;

		_suppressSettings = true;
		try
		{
			NormalizeFormatsForProfile(preferPrimary: true);
			if (!SupportsMap)
				LinkCampaign = false;
		}
		finally
		{
			_suppressSettings = false;
		}

		OnSettingChanged();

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
	partial void OnRoadMaterialChanged(string value) => OnSettingChanged();
	partial void OnWaterMaterialChanged(string value) => OnSettingChanged();
	partial void OnGrassMaterialChanged(string value) => OnSettingChanged();
	partial void OnRailBedMaterialChanged(string value) => OnSettingChanged();
	partial void OnRailSteelMaterialChanged(string value) => OnSettingChanged();
	partial void OnFenceMaterialChanged(string value) => OnSettingChanged();
	partial void OnRouteMaterialChanged(string value) => OnSettingChanged();
	partial void OnCompileAfterExportChanged(bool value) => OnCompileSettingChanged();
	partial void OnTileMaxFacesTextChanged(string value) => OnTileSettingChanged();
	partial void OnLinkCampaignChanged(bool value)
	{
		if (!_suppressSettings && value && !CanLinkCampaign)
		{
			_suppressSettings = true;
			try
			{
				LinkCampaign = false;
			}
			finally
			{
				_suppressSettings = false;
			}
		}

		OnTileSettingChanged();
	}

	partial void OnTileEnabledChanged(bool value)
	{
		if (!_suppressSettings && !value && LinkCampaign)
		{
			_suppressSettings = true;
			try
			{
				LinkCampaign = false;
			}
			finally
			{
				_suppressSettings = false;
			}
		}

		OnPropertyChanged(nameof(CanLinkCampaign));
		OnTileSettingChanged();
	}

	partial void OnToolsPathChanged(string value) => OnCompileSettingChanged();
	partial void OnGameDirectoryChanged(string value) => OnCompileSettingChanged();
	partial void OnMapsDirectoryChanged(string value) => OnCompileSettingChanged();
	partial void OnGameCommonDirectoryChanged(string value) => SaveSettings();
	partial void OnGameExecutablePathChanged(string value) => SaveSettings();
	partial void OnRunVisibilityChanged(bool value) => OnCompileSettingChanged();
	partial void OnRunLightingChanged(bool value) => OnCompileSettingChanged();
	partial void OnCompileThreadsTextChanged(string value) => OnCompileSettingChanged();
	partial void OnSuppressConsoleChanged(bool value) => OnCompileSettingChanged();
	partial void OnFastVisChanged(bool value) => OnCompileSettingChanged();
	partial void OnFastRadChanged(bool value) => OnCompileSettingChanged();
	partial void OnVisMaxDistanceTextChanged(string value) => OnCompileSettingChanged();
	partial void OnLowMemoryRadChanged(bool value) => OnCompileSettingChanged();
	partial void OnTexDataKbTextChanged(string value) => OnCompileSettingChanged();
	partial void OnLightDataKbTextChanged(string value) => OnCompileSettingChanged();
	partial void OnOnlyEntitiesChanged(bool value) => OnCompileSettingChanged();
	partial void OnIncrementalRadChanged(bool value) => OnCompileSettingChanged();

	private void OnCompileSettingChanged()
	{
		if (_suppressSettings)
			return;

		SaveSettings();
		_compileIssues = [];
		RebuildIssues();
	}

	private void OnTileSettingChanged()
	{
		if (_suppressSettings)
			return;

		SaveSettings();
		ScheduleAnalysis();
		NotifyState();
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
		_settings.ImportRoads = ImportRoads;
		_settings.ImportVegetation = ImportVegetation;
		_settings.LayersMask = CurrentLayers().Mask;
		_settings.ScaleText = ScaleText ?? string.Empty;
		_settings.RotationText = RotationText ?? string.Empty;
		_settings.Wad = NormalizeOptional(Wad);
		_settings.Wall = NormalizeOptional(WallMaterial);
		_settings.Roof = NormalizeOptional(RoofMaterial);
		_settings.Ceiling = NormalizeOptional(CeilingMaterial);
		_settings.Ground = NormalizeOptional(GroundMaterial);
		_settings.Sky = NormalizeOptional(SkyMaterial);
		_settings.Road = NormalizeOptional(RoadMaterial);
		_settings.Water = NormalizeOptional(WaterMaterial);
		_settings.Grass = NormalizeOptional(GrassMaterial);
		_settings.RailBed = NormalizeOptional(RailBedMaterial);
		_settings.RailSteel = NormalizeOptional(RailSteelMaterial);
		_settings.Fence = NormalizeOptional(FenceMaterial);
		_settings.Route = NormalizeOptional(RouteMaterial);
		_settings.CompileAfterExport = CompileAfterExport;
		_settings.TileEnabled = TileEnabled;
		_settings.TileMaxFacesText = TileMaxFacesText ?? string.Empty;
		_settings.LinkCampaign = LinkCampaign;
		_settings.ToolsDirectory = NormalizeOptional(ToolsPath);
		_settings.GameDirectory = NormalizeOptional(GameDirectory);
		_settings.MapsDirectory = NormalizeOptional(MapsDirectory);
		_settings.GameCommonDirectory = string.IsNullOrWhiteSpace(GameCommonDirectory)
			? AppSettings.DefaultGameCommonDirectory()
			: GameCommonDirectory.Trim();
		_settings.GameExecutablePath = NormalizeOptional(GameExecutablePath);
		_settings.RunVisibility = RunVisibility;
		_settings.RunLighting = RunLighting;
		_settings.CompileThreadsText = CompileThreadsText ?? string.Empty;
		_settings.SuppressConsole = SuppressConsole;
		_settings.FastVis = FastVis;
		_settings.FastRad = FastRad;
		_settings.VisMaxDistanceText = VisMaxDistanceText ?? string.Empty;
		_settings.LowMemoryRad = LowMemoryRad;
		_settings.TexDataKbText = TexDataKbText ?? string.Empty;
		_settings.LightDataKbText = LightDataKbText ?? string.Empty;
		_settings.OnlyEntities = OnlyEntities;
		_settings.IncrementalRad = IncrementalRad;
		_settings.OverturePath = NormalizeOptional(OverturePath);
		_settings.AddOvertureBuildings = AddOvertureBuildings;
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

	private IDataAcquisitionService GetDataService() => _dataService ??= new DataAcquisitionService();

	[RelayCommand]
	private async Task GetMapDataAsync()
	{
		if (!CanDownloadData)
			return;

		try
		{
			var dialogViewModel = new MapDataViewModel(GetDataService(), _dialogs, CurrentDirectoryHint(), SuggestedDataName());
			await _dialogs.ShowGetMapDataAsync(dialogViewModel);
			if (dialogViewModel.Result is not { } result)
				return;
			await ApplyDownloadedDataAsync(result);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			AddUiError("data.dialog.failed", $"Could not get map data: {ex.Message}");
			StatusMessage = $"Could not get map data: {ex.Message}";
		}
	}

	private async Task ApplyDownloadedDataAsync(DataDownloadResult result)
	{
		string? directory = result.OsmPath is not null
			? Path.GetDirectoryName(result.OsmPath)
			: result.OverturePath is not null ? Path.GetDirectoryName(result.OverturePath) : null;
		if (!string.IsNullOrWhiteSpace(directory))
			OutputDirectory = directory;

		if (result.OsmPath is not null)
		{
			bool previous = _suppressSettings;
			_suppressSettings = true;
			try
			{
				OverturePath = result.OverturePath ?? string.Empty;
			}
			finally
			{
				_suppressSettings = previous;
			}
			SaveSettings();
			await LoadFileAsync(result.OsmPath);
			return;
		}

		if (result.OverturePath is not null)
		{
			OverturePath = result.OverturePath;
			if (_baseLoadedMap is null)
				StatusMessage = $"Downloaded Overture buildings to {Path.GetFileName(result.OverturePath)}. Open an OSM file to convert with them.";
		}
	}

	private string CurrentDirectoryHint()
	{
		if (!string.IsNullOrWhiteSpace(OutputDirectory))
			return OutputDirectory;
		if (!string.IsNullOrWhiteSpace(InputPath))
		{
			try
			{
				string? directory = Path.GetDirectoryName(Path.GetFullPath(InputPath));
				if (!string.IsNullOrWhiteSpace(directory))
					return directory;
			}
			catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
			{
				// Fall back to the documents folder.
			}
		}

		return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
	}

	private string SuggestedDataName()
	{
		if (string.IsNullOrWhiteSpace(InputPath))
			return "map";
		string name = Path.GetFileName(InputPath);
		foreach (string suffix in new[] { ".osm.pbf", ".pbf", ".osm" })
		{
			if (name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
			{
				name = name[..^suffix.Length];
				break;
			}
		}
		return string.IsNullOrWhiteSpace(name) ? "map" : name;
	}

	[RelayCommand]
	private async Task ChooseOvertureFileAsync()
	{
		if (!CanEditOverture)
			return;

		string? path;
		try
		{
			path = await _dialogs.PickOvertureFileAsync(CurrentDirectoryHint());
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			AddUiError("dialog.failed", $"Could not open the file picker: {ex.Message}");
			return;
		}

		if (string.IsNullOrWhiteSpace(path))
			return;
		OverturePath = path;
	}

	[RelayCommand]
	private void ClearOvertureFile()
	{
		if (!CanEditOverture || !HasOverture)
			return;
		OverturePath = string.Empty;
	}

	partial void OnOverturePathChanged(string value)
	{
		OnPropertyChanged(nameof(HasOverture));
		OnPropertyChanged(nameof(OvertureFileName));
		if (!_suppressSettings)
			SaveSettings();
		if (!_suppressSettings && CanEditOverture && _baseLoadedMap is not null)
			_ = ReapplyOvertureAsync();
	}

	partial void OnAddOvertureBuildingsChanged(bool value)
	{
		if (!_suppressSettings)
			SaveSettings();
		if (!_suppressSettings && CanEditOverture && _baseLoadedMap is not null && HasOverture)
			_ = ReapplyOvertureAsync();
	}

	private static LoadedMap ApplyOverture(LoadedMap map, string? overturePath, bool addMissingFootprints, CancellationToken ct)
	{
		if (string.IsNullOrWhiteSpace(overturePath))
			return map;

		ct.ThrowIfCancellationRequested();
		string fullPath;
		try
		{
			fullPath = Path.GetFullPath(overturePath.Trim());
		}
		catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
		{
			throw new InvalidDataException($"The Overture file path is not valid: {ex.Message}", ex);
		}

		if (!File.Exists(fullPath))
			throw new FileNotFoundException($"The Overture file '{Path.GetFileName(fullPath)}' was not found.", fullPath);

		string content = File.ReadAllText(fullPath);
		ct.ThrowIfCancellationRequested();
		List<OvertureBuildingRecord> records = OvertureBuildingEnricher.ParseOvertureGeoJson(content);
		if (records.Count == 0)
			throw new InvalidDataException("The Overture file contains no building footprints.");
		OsmMap enriched = OvertureBuildingEnricher.EnrichMap(map.Map, records, addMissingFootprints);
		return map.WithMap(enriched);
	}

	private async Task ReapplyOvertureAsync()
	{
		LoadedMap? baseMap = _baseLoadedMap;
		if (baseMap is null)
			return;

		CancelAnalysis();
		_overtureCts?.Cancel();
		_overtureCts?.Dispose();
		var cts = new CancellationTokenSource();
		_overtureCts = cts;
		string overturePath = OverturePath;
		bool addMissing = AddOvertureBuildings;
		bool readyForAnalysis = false;

		IsLoading = true;
		IsProgressIndeterminate = true;
		ProgressValue = 0;
		StatusMessage = string.IsNullOrWhiteSpace(overturePath)
			? "Removing Overture buildings..."
			: $"Adding Overture buildings from {Path.GetFileName(overturePath.Trim())}...";
		NotifyState();

		try
		{
			LoadedMap enriched = await Task.Run(
				() => ApplyOverture(baseMap, overturePath, addMissing, cts.Token), cts.Token);
			if (cts.IsCancellationRequested || !ReferenceEquals(_overtureCts, cts) || !ReferenceEquals(_baseLoadedMap, baseMap))
				return;

			_loadedMap = enriched;
			MapDetails = BuildMapDetails(enriched);
			ProgressValue = 100;
			readyForAnalysis = true;
		}
		catch (OperationCanceledException)
		{
			return;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			if (!ReferenceEquals(_overtureCts, cts) || !ReferenceEquals(_baseLoadedMap, baseMap))
				return;
			_loadedMap = baseMap;
			MapDetails = BuildMapDetails(baseMap);
			AddUiError("overture.failed", $"Could not use Overture buildings: {ex.Message}");
			StatusMessage = $"Could not use Overture buildings: {ex.Message}";
			readyForAnalysis = true;
		}
		finally
		{
			if (ReferenceEquals(_overtureCts, cts))
			{
				_overtureCts = null;
				IsLoading = false;
				IsProgressIndeterminate = false;
				OnPropertyChanged(nameof(HasMap));
				NotifyState();
				cts.Dispose();
				if (readyForAnalysis)
					await StartAnalysisAsync(useDebounce: false);
			}
			else
			{
				cts.Dispose();
			}
		}
	}

	private async Task LoadFileAsync(string path)
	{
		CancelAnalysis();
		_overtureCts?.Cancel();
		_overtureCts?.Dispose();
		_overtureCts = null;
		_loadCts?.Cancel();
		_loadCts = null;

		_loadedMap = null;
		_baseLoadedMap = null;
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

		LoadedMap? baseLoaded = null;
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
			baseLoaded = await Task.Run(() => _service.Load(path, cts.Token, progress), cts.Token);
			loaded = baseLoaded;
			Interlocked.Exchange(ref progressFinished, 1);
			if (!string.IsNullOrWhiteSpace(OverturePath))
			{
				StatusMessage = $"Adding Overture buildings from {Path.GetFileName(OverturePath.Trim())}...";
				try
				{
					string overturePath = OverturePath;
					bool addMissing = AddOvertureBuildings;
					loaded = await Task.Run(() => ApplyOverture(loaded, overturePath, addMissing, cts.Token), cts.Token);
				}
				catch (OperationCanceledException)
				{
					throw;
				}
				catch (Exception ex) when (ex is not OutOfMemoryException)
				{
					AddUiError("overture.failed", $"Could not use Overture buildings: {ex.Message}");
				}
			}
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

		_baseLoadedMap = baseLoaded;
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
			ImportRoads = ImportRoads,
			ImportVegetation = ImportVegetation,
			Layers = CurrentLayers(),
			Wad = objOnly ? null : NormalizeOptional(Wad),
			Materials = new MaterialOverrides
			{
				Wall = NormalizeOptional(WallMaterial),
				Roof = NormalizeOptional(RoofMaterial),
				Ceiling = NormalizeOptional(CeilingMaterial),
				Ground = NormalizeOptional(GroundMaterial),
				Sky = NormalizeOptional(SkyMaterial),
				Road = NormalizeOptional(RoadMaterial),
				Water = NormalizeOptional(WaterMaterial),
				Grass = NormalizeOptional(GrassMaterial),
				RailBed = NormalizeOptional(RailBedMaterial),
				RailSteel = NormalizeOptional(RailSteelMaterial),
				Fence = NormalizeOptional(FenceMaterial),
				Route = NormalizeOptional(RouteMaterial)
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
		string stem = Path.GetFileNameWithoutExtension(InputPath);
		bool tiled = TileEnabled;
		int tileBudget = 0;
		MapTilePlan? tilePlan = null;
		IReadOnlyDictionary<string, IReadOnlyList<CampaignGate>>? campaign = null;
		string? manifestPath = null;
		if (tiled && !ValidateTilingSettings(options, out tileBudget))
			return;

		if (tiled)
		{
			try
			{
				tilePlan = TilePlanner.Plan(_loadedMap.Map, options, tileBudget);
				if (LinkCampaign)
					campaign = CampaignPlanner.Plan(_loadedMap.Map, tilePlan, options, stem);
			}
			catch (Exception ex) when (ex is MapLimitException or ArgumentException)
			{
				_exportIssues = [new ConversionIssue(IssueSeverity.Error, "tiles.plan", ex.Message, Field: "tileMaxFaces")];
				RebuildIssues();
				StatusMessage = "Tiling setup failed. Check the issues panel for details.";
				return;
			}

			manifestPath = Path.Combine(outputDirectory, stem + ".tiles.json");
		}

		List<ConversionJob> jobs = tiled
			? BuildTiledJobs(outputDirectory, stem, options, tilePlan!, campaign)
			: BuildJobs(outputDirectory, options);
		if (jobs.Count == 0)
		{
			StatusMessage = "Select at least one export format.";
			return;
		}

		int compileThreads = 0;
		if (CompileAfterExport && !TryParseCompileThreads(out compileThreads))
			return;

		int visMaxDistance = 0;
		if (!string.IsNullOrWhiteSpace(VisMaxDistanceText?.Trim()) &&
			(!int.TryParse(VisMaxDistanceText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out visMaxDistance) || visMaxDistance <= 0))
		{
			_compileIssues =
			[
				new ConversionIssue(
					IssueSeverity.Error,
					"vis-maxdistance.invalid",
					"VIS max distance must be a whole number greater than zero, or leave the field empty for unlimited.",
					Field: "visMaxDistance")
			];
			RebuildIssues();
			StatusMessage = "Compile setup failed. Check the issues panel for details.";
			return;
		}

		int texDataKb = 0;
		if (!string.IsNullOrWhiteSpace(TexDataKbText?.Trim()) &&
			(!int.TryParse(TexDataKbText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out texDataKb) || texDataKb <= 0))
		{
			_compileIssues =
			[
				new ConversionIssue(
					IssueSeverity.Error,
					"texdata.invalid",
					"Texture data limit (KB) must be a whole number greater than zero, or leave the field empty for default.",
					Field: "texDataKb")
			];
			RebuildIssues();
			StatusMessage = "Compile setup failed. Check the issues panel for details.";
			return;
		}

		int lightDataKb = 0;
		if (!string.IsNullOrWhiteSpace(LightDataKbText?.Trim()) &&
			(!int.TryParse(LightDataKbText.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out lightDataKb) || lightDataKb <= 0))
		{
			_compileIssues =
			[
				new ConversionIssue(
					IssueSeverity.Error,
					"lightdata.invalid",
					"Lighting data limit (KB) must be a whole number greater than zero, or leave the field empty for default.",
					Field: "lightDataKb")
			];
			RebuildIssues();
			StatusMessage = "Compile setup failed. Check the issues panel for details.";
			return;
		}

		var compileOptions = new CompileOptions
		{
			ToolsDirectory = NormalizeOptional(ToolsPath),
			GameDirectory = NormalizeOptional(GameDirectory),
			MapsDirectory = NormalizeOptional(MapsDirectory),
			RunVisibility = RunVisibility,
			RunLighting = RunLighting,
			Threads = compileThreads,
			SuppressConsole = SuppressConsole,
			FastVis = FastVis,
			FastRad = FastRad,
			VisMaxDistance = visMaxDistance,
			LowMemoryRad = LowMemoryRad,
			TexDataKb = texDataKb,
			LightDataKb = lightDataKb,
			OnlyEntities = OnlyEntities,
			IncrementalRad = IncrementalRad
		};
		var compilePlans = new List<CompilationPlan>();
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

			if (tiled)
			{
				foreach (MapTile tile in tilePlan!.Tiles)
				{
					string suffix = $"{stem}_{tile.Name}";
					string compileSourcePath = Path.Combine(outputDirectory, suffix + (SupportsVmf ? ".vmf" : ".map"));
					CompilePlanResult planResult = _compiler.Plan(options.WithBounds(tile.Bounds), compileSourcePath, compileOptions);
					if (planResult.Plan is null)
					{
						_compileIssues = planResult.Issues.ToList();
						RebuildIssues();
						StatusMessage = $"Compile setup failed for tile {tile.Name}. Check the issues panel for details.";
						return;
					}

					compilePlans.Add(planResult.Plan);
				}
			}
			else
			{
				string compileSourcePath = Path.Combine(outputDirectory, stem + (SupportsVmf ? ".vmf" : ".map"));
				CompilePlanResult planResult = _compiler.Plan(options, compileSourcePath, compileOptions);
				if (planResult.Plan is null)
				{
					_compileIssues = planResult.Issues.ToList();
					RebuildIssues();
					StatusMessage = "Compile setup failed. Check the issues panel for details.";
					return;
				}

				compilePlans.Add(planResult.Plan);
			}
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

		foreach (CompilationPlan compilePlan in compilePlans)
		{
			if (File.Exists(compilePlan.OutputBspPath))
				existingFiles.Add(compilePlan.OutputBspPath);
		}

		if (manifestPath is not null && File.Exists(manifestPath))
			existingFiles.Add(manifestPath);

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
		if (tiled)
		{
			foreach (MapTile tile in tilePlan!.Tiles.Where(tile => tile.ExceedsBudget))
			{
				_exportIssues.Add(new ConversionIssue(
					IssueSeverity.Warning,
					"tiles.over-budget",
					string.Create(CultureInfo.InvariantCulture,
						$"Tile {tile.Name} is estimated at {tile.EstimatedFaceDefinitions} faces, above the {tilePlan.FaceBudget} face budget; no smaller spatial split was possible."),
					Field: "tileMaxFaces"));
			}
		}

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
		StatusMessage = tiled ? $"Exporting {tilePlan!.Tiles.Count} tiles..." : "Exporting...";
		NotifyState();

		int progressFinished = 0;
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
			_exportIssues.AddRange(result.Issues);
			RebuildIssues();

			if (!result.Succeeded)
			{
				StatusMessage = "Export failed. Check the issues panel for details.";
				return;
			}

			int exportedFiles = result.Files.Count;
			if (tiled)
			{
				TileManifest.Write(manifestPath!, stem, tilePlan!, campaign);
				int tileCount = tilePlan!.Tiles.Count;
				StatusMessage = $"Exported {exportedFiles} file{(exportedFiles == 1 ? string.Empty : "s")} for {tileCount} tile{(tileCount == 1 ? string.Empty : "s")} to {outputDirectory}.";
			}
			else
			{
				StatusMessage = $"Exported {exportedFiles} file{(exportedFiles == 1 ? string.Empty : "s")} to {outputDirectory}.";
			}

			if (compilePlans.Count == 0)
				return;

			IsCompiling = true;
			IsProgressIndeterminate = true;
			ProgressValue = 0;
			NotifyState();
			int compiledCount = 0;
			string? lastOutputPath = null;
			for (int index = 0; index < compilePlans.Count; index++)
			{
				CompilationPlan compilePlan = compilePlans[index];
				string? tileLabel = tiled ? tilePlan!.Tiles[index].Name : null;
				StatusMessage = tiled
					? $"Compiling {tileLabel} ({index + 1}/{compilePlans.Count}) with {compilePlan.ToolchainName}..."
					: $"Compiling {Path.GetFileName(compilePlan.SourcePath)} with {compilePlan.ToolchainName}...";
				int compileProgressFinished = 0;
				var compileProgress = new Progress<ConversionProgress>(p =>
				{
					if (Volatile.Read(ref compileProgressFinished) == 0
						&& !cts.IsCancellationRequested
						&& sequence == _exportVersion && IsCompiling)
						OnProgress(p);
				});
				CompilationResult compileResult;
				try
				{
					compileResult = await Task.Run(
						() => _compiler.Compile(compilePlan, cts.Token, compileProgress),
						cts.Token);
				}
				finally
				{
					Interlocked.Exchange(ref compileProgressFinished, 1);
				}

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
						Target = compilePlan.Target,
						ResolvedWads = compilePlan.AutoWads.Count > 0 ? compilePlan.AutoWads : null,
						CompileFlags = FormatCompileFlags(compilePlan),
						StageDetails = BuildStageSummaries(compileResult)
					});
					OnResultsChanged();
					compiledCount++;
					lastOutputPath = compileResult.OutputPath;
					continue;
				}

				_compileIssues = compileResult.Issues
					.Select(issue => tileLabel is null ? issue : issue with { Message = $"{tileLabel}: {issue.Message}" })
					.ToList();
				if (_compileIssues.All(issue => issue.Severity != IssueSeverity.Error))
				{
					_compileIssues.Add(new ConversionIssue(
						IssueSeverity.Error,
						"compile.failed",
						tileLabel is null ? "Compilation failed without producing a BSP file." : $"{tileLabel}: Compilation failed without producing a BSP file."));
				}

				RebuildIssues();
				StatusMessage = tiled
					? $"Compilation failed for tile {tileLabel}. Check the issues panel for details."
					: "Compilation failed. Check the issues panel for details.";
				return;
			}

			if (tiled)
			{
				int tileCount = tilePlan!.Tiles.Count;
				StatusMessage = $"Exported {exportedFiles} file{(exportedFiles == 1 ? string.Empty : "s")} for {tileCount} tile{(tileCount == 1 ? string.Empty : "s")} and compiled {compiledCount} BSP{(compiledCount == 1 ? string.Empty : "s")} with {compilePlans[0].ToolchainName}.";
			}
			else
			{
				StatusMessage = $"Exported {exportedFiles} file{(exportedFiles == 1 ? string.Empty : "s")} and compiled {Path.GetFileName(lastOutputPath ?? compilePlans[0].OutputBspPath)} with {compilePlans[0].ToolchainName}.";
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

	private bool TryParseCompileThreads(out int threads)
	{
		threads = 0;
		string? text = CompileThreadsText?.Trim();
		if (string.IsNullOrEmpty(text))
			return true;

		if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out threads) && threads > 0)
			return true;

		_compileIssues =
		[
			new ConversionIssue(
				IssueSeverity.Error,
				"threads.invalid",
				"Compiler threads must be a whole number greater than zero, or leave the field empty to use all available logical processors.",
				Field: "compileThreads")
		];
		RebuildIssues();
		StatusMessage = "Compile setup failed. Check the issues panel for details.";
		return false;
	}

	private bool ValidateTilingSettings(MapOptions options, out int faceBudget)
	{
		faceBudget = 0;
		var issues = new List<ConversionIssue>();
		if (!int.TryParse(TileMaxFacesText?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out faceBudget)
			|| faceBudget <= MapTilePlan.ShellFaceDefinitions)
		{
			issues.Add(new ConversionIssue(
				IssueSeverity.Error,
				"tiles.invalid-budget",
				$"Tile face budget must be a whole number greater than {MapTilePlan.ShellFaceDefinitions} (the six shell boxes use {MapTilePlan.ShellFaceDefinitions} faces).",
				Field: "tileMaxFaces"));
		}

		if (LinkCampaign)
		{
			if (!SupportsMap)
			{
				issues.Add(new ConversionIssue(
					IssueSeverity.Error,
					"tiles.link-profile",
					"Campaign linking supports GoldSrc profiles only (hl1, cs16, sven, xash).",
					Field: "linkCampaign"));
			}

			if (!ExportMap)
			{
				issues.Add(new ConversionIssue(
					IssueSeverity.Error,
					"tiles.link-format",
					"Campaign linking requires MAP output. Select MAP or turn off campaign linking.",
					Field: "linkCampaign"));
			}

			if (Math.Abs(options.RotationDegrees) > 1e-9)
			{
				issues.Add(new ConversionIssue(
					IssueSeverity.Error,
					"tiles.link-rotation",
					"Campaign linking requires rotation 0 because trigger brushes are axis-aligned.",
					Field: "rotation"));
			}
		}

		if (issues.Count == 0)
			return true;

		_exportIssues = issues;
		RebuildIssues();
		StatusMessage = "Tiling setup failed. Check the issues panel for details.";
		return false;
	}

	private List<ConversionJob> BuildTiledJobs(
		string outputDirectory,
		string stem,
		MapOptions options,
		MapTilePlan tilePlan,
		IReadOnlyDictionary<string, IReadOnlyList<CampaignGate>>? campaign)
	{
		var jobs = new List<ConversionJob>();
		foreach (MapTile tile in tilePlan.Tiles)
		{
			string suffix = $"{stem}_{tile.Name}";
			MapOptions tileOptions = options.WithBounds(tile.Bounds);
			MapOptions mapOptions = tileOptions;
			if (campaign is not null && campaign.TryGetValue(tile.Name, out IReadOnlyList<CampaignGate>? gates) && gates.Count > 0)
			{
				mapOptions = tileOptions.Clone();
				mapOptions.CampaignGates = gates;
			}

			if (ExportObj)
				jobs.Add(new ConversionJob(ExportFormat.Obj, tileOptions, Path.Combine(outputDirectory, suffix + ".obj")));
			if (ExportMap)
				jobs.Add(new ConversionJob(ExportFormat.Map, mapOptions, Path.Combine(outputDirectory, suffix + ".map")));
			if (ExportVmf)
				jobs.Add(new ConversionJob(ExportFormat.Vmf, tileOptions, Path.Combine(outputDirectory, suffix + ".vmf")));
		}

		return jobs;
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

	private static string? FormatCompileFlags(CompilationPlan plan)
	{
		List<string> flags = [];
		if (plan.FastVis)
			flags.Add("fast VIS");
		if (plan.FastRad)
			flags.Add("fast RAD");
		if (plan.LowMemoryRad)
			flags.Add("sparse VIS matrix");
		if (plan.IncrementalRad)
			flags.Add("incremental RAD");
		if (plan.VisMaxDistance > 0)
			flags.Add($"VIS max distance {plan.VisMaxDistance}");
		if (plan.TexDataKb > 0)
			flags.Add($"texdata {plan.TexDataKb} KB");
		if (plan.LightDataKb > 0)
			flags.Add($"lightdata {plan.LightDataKb} KB");
		flags.Add($"{plan.EffectiveThreads} thread{(plan.EffectiveThreads == 1 ? string.Empty : "s")}");
		return string.Join(" · ", flags);
	}

	private static IReadOnlyList<StageSummary> BuildStageSummaries(CompilationResult result)
	{
		List<StageSummary> summaries = [];
		foreach (CompileStageResult stage in result.Stages)
		{
			if (stage.Skipped)
				continue;

			string[] outputLines = stage.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			string? outputTail = outputLines.Length == 0
				? null
				: string.Join("\n", outputLines[^Math.Min(outputLines.Length, 12)..]);
			summaries.Add(new StageSummary(
				stage.DisplayName,
				Path.GetFileName(stage.ExecutablePath),
				stage.Arguments ?? [],
				stage.ExitCode,
				outputTail));
		}

		return summaries;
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
		OnPropertyChanged(nameof(CanEditOverture));
		OnPropertyChanged(nameof(CanDownloadData));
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
