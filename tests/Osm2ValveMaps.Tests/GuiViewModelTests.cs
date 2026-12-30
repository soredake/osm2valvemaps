using System.Globalization;
using Osm2ValveMaps.Core;
using Osm2ValveMaps.Gui.Services;
using Osm2ValveMaps.Gui.ViewModels;

namespace Osm2ValveMaps.Tests;

public class GuiViewModelTests
{
	private static MainWindowViewModel CreateViewModel(
		IConversionService? service = null,
		FakeSettingsStore? store = null,
		FakeDialogService? dialogs = null,
		ICompilationService? compiler = null,
		IGameLauncher? gameLauncher = null) =>
		new(service ?? new ConversionService(), store ?? new FakeSettingsStore(), dialogs ?? new FakeDialogService(), TimeSpan.Zero, compiler, gameLauncher);

	private static async Task<(MainWindowViewModel ViewModel, FakeDialogService Dialogs, FakeSettingsStore Store, TempDirectory Temp, string Input)> OpenSimpleAsync(
		IConversionService? service = null,
		AppSettings? settings = null,
		FakeDialogService? dialogs = null,
		ICompilationService? compiler = null,
		IGameLauncher? gameLauncher = null)
	{
		var temp = new TempDirectory();
		string input = temp.File("building.osm");
		File.WriteAllText(input, TestHelpers.SimpleOsm);
		dialogs ??= new FakeDialogService();
		dialogs.NextOpenPath = input;
		var store = new FakeSettingsStore(settings);
		MainWindowViewModel viewModel = CreateViewModel(service, store, dialogs, compiler, gameLauncher);
		await viewModel.OpenFileCommand.ExecuteAsync(null);
		return (viewModel, dialogs, store, temp, input);
	}

	[Fact]
	public void Defaults_UseRequestedSteamCommonDirectory()
	{
		Assert.Equal(AppSettings.DefaultGameCommonDirectory(), new AppSettings().GameCommonDirectory);
		if (OperatingSystem.IsWindows())
			Assert.Equal(@"C:\Program Files (x86)\Steam\steamapps\common", new AppSettings().GameCommonDirectory);
	}

	[Fact]
	public void Defaults_SelectVmfAndSourceProfile()
	{
		MainWindowViewModel viewModel = CreateViewModel();

		Assert.True(viewModel.ExportVmf);
		Assert.False(viewModel.ExportMap);
		Assert.False(viewModel.ExportObj);
		Assert.Equal(MapTarget.Hl2, viewModel.SelectedProfile.Target);
		Assert.Equal("1", viewModel.ScaleText);
		Assert.Equal("0", viewModel.RotationText);
		Assert.False(viewModel.HasMap);
		Assert.True(viewModel.ShowNoMap);
		Assert.False(viewModel.CanExport);
		Assert.Contains("Ask every time", viewModel.OverwriteMemoryText);
	}

	[Fact]
	public void Settings_AreLoadedFromStore()
	{
		var store = new FakeSettingsStore(new AppSettings
		{
			Profile = MapTarget.Cs16,
			ExportVmf = false,
			ExportMap = true,
			ScaleText = "0.5",
			RotationText = "15",
			Wad = "cstrike.wad",
			Wall = "WALL_1",
			RememberOverwrite = true
		});

		MainWindowViewModel viewModel = CreateViewModel(store: store);

		Assert.Equal(MapTarget.Cs16, viewModel.SelectedProfile.Target);
		Assert.False(viewModel.ExportVmf);
		Assert.True(viewModel.ExportMap);
		Assert.Equal("0.5", viewModel.ScaleText);
		Assert.Equal("15", viewModel.RotationText);
		Assert.Equal("cstrike.wad", viewModel.Wad);
		Assert.Equal("WALL_1", viewModel.WallMaterial);
		Assert.True(viewModel.CanResetOverwriteMemory);
		Assert.Contains("Always overwrite", viewModel.OverwriteMemoryText);
	}

	[Fact]
	public async Task OpenFile_LoadsMapAnalysisAndDefaultsOutputToInputDirectory()
	{
		(MainWindowViewModel viewModel, _, _, TempDirectory temp, string input) = await OpenSimpleAsync();
		using (temp)
		{
			Assert.True(viewModel.HasMap);
			Assert.False(viewModel.ShowNoMap);
			Assert.Equal(input, viewModel.InputPath);
			Assert.Equal("building.osm", viewModel.InputFileName);
			Assert.Equal(Path.GetFullPath(temp.Path), Path.GetFullPath(viewModel.OutputDirectory));
			Assert.Contains("Buildings: 1", viewModel.MapDetails);
			Assert.NotNull(viewModel.Preview);
			Assert.True(viewModel.HasPreview);
			Assert.True(viewModel.CanExport);
			Assert.Equal(100.0, viewModel.ProgressValue);
			Assert.False(viewModel.IsProgressIndeterminate);
		}
	}

	[Fact]
	public async Task OpenFile_InvalidXml_ReportsLoadErrorAndKeepsMapEmpty()
	{
		using var temp = new TempDirectory();
		string input = temp.File("broken.osm");
		File.WriteAllText(input, "not xml");
		var dialogs = new FakeDialogService { NextOpenPath = input };
		MainWindowViewModel viewModel = CreateViewModel(dialogs: dialogs);

		await viewModel.OpenFileCommand.ExecuteAsync(null);

		Assert.False(viewModel.HasMap);
		Assert.True(viewModel.ShowNoMap);
		Assert.Null(viewModel.Preview);
		Assert.False(viewModel.CanExport);
		Assert.Contains("Could not load map", viewModel.StatusMessage);
		IssueItem issue = Assert.Single(viewModel.Issues);
		Assert.Equal("load.failed", issue.Code);
		Assert.Equal(IssueSeverity.Error, issue.Severity);
	}

	[Fact]
	public async Task Export_DefaultSettings_WritesOnlyVmfWithSourceProfile()
	{
		(MainWindowViewModel viewModel, _, _, TempDirectory temp, _) = await OpenSimpleAsync();
		using (temp)
		{
			await viewModel.ExportCommand.ExecuteAsync(null);

			Assert.True(viewModel.HasResults);
			ResultItem result = Assert.Single(viewModel.Results);
			Assert.Equal("VMF", result.FormatLabel);
			Assert.Contains("(hl2)", result.Summary);
			string vmfPath = Path.Combine(temp.Path, "building.vmf");
			Assert.True(File.Exists(vmfPath));
			string vmf = File.ReadAllText(vmfPath);
			Assert.Contains("\"classname\" \"info_player_start\"", vmf);
			Assert.Contains("\"material\" \"building_template/building_template007c\"", vmf);
			Assert.False(File.Exists(Path.Combine(temp.Path, "building.map")));
			Assert.False(File.Exists(Path.Combine(temp.Path, "building.obj")));
		}
	}

	/// <summary>
	/// The engine resolves <c>+map</c> against the file name on disk, so a Cyrillic extract name has
	/// to be transliterated when the outputs are written rather than at launch time.
	/// </summary>
	[Fact]
	public async Task Export_TransliteratesNonAsciiInputNameIntoLaunchableMapName()
	{
		using var temp = new TempDirectory();
		// "Vodogray parfumiv" written in Cyrillic, with a space between the words.
		string input = temp.File("\u0412\u043e\u0434\u043e\u0433\u0440\u0430\u0439 \u043f\u0430\u0440\u0444\u0443\u043c\u0456\u0432.osm");
		File.WriteAllText(input, TestHelpers.SimpleOsm);
		var dialogs = new FakeDialogService { NextOpenPath = input };
		MainWindowViewModel viewModel = CreateViewModel(dialogs: dialogs);

		await viewModel.OpenFileCommand.ExecuteAsync(null);
		await viewModel.ExportCommand.ExecuteAsync(null);

		Assert.True(viewModel.HasResults);
		ResultItem result = Assert.Single(viewModel.Results);
		Assert.Equal("Vodogray_parfumiv", Path.GetFileNameWithoutExtension(result.Path));
		Assert.True(File.Exists(Path.Combine(temp.Path, "Vodogray_parfumiv.vmf")));
		IssueItem issue = Assert.Single(viewModel.Issues, item => item.Code == "map.name");
		Assert.Equal(IssueSeverity.Info, issue.Severity);
		Assert.Contains("\u0412\u043e\u0434\u043e\u0433\u0440\u0430\u0439", issue.Message);
		Assert.Contains("Vodogray_parfumiv", viewModel.StatusMessage);
	}

	[Fact]
	public void ProfileSwitch_ReplacesIncompatibleFormatAndKeepsObjectExport()
	{
		MainWindowViewModel viewModel = CreateViewModel();
		viewModel.ExportObj = true;
		viewModel.SelectedProfile = viewModel.ProfileOptions.Single(option => option.Target == MapTarget.Sven);

		Assert.False(viewModel.SupportsVmf);
		Assert.True(viewModel.SupportsMap);
		Assert.False(viewModel.ExportVmf);
		Assert.True(viewModel.ExportMap);
		Assert.True(viewModel.ExportObj);
		Assert.Contains("VMF is for the hl2", viewModel.ProfileNote);

		viewModel.ExportVmf = true;
		Assert.False(viewModel.ExportVmf);
		viewModel.ExportMap = false;
		Assert.False(viewModel.ExportVmf);
		Assert.False(viewModel.ExportMap);

		viewModel.SelectedProfile = viewModel.ProfileOptions.Single(option => option.Target == MapTarget.Hl2);

		Assert.True(viewModel.SupportsVmf);
		Assert.False(viewModel.SupportsMap);
		Assert.True(viewModel.ExportVmf);
		Assert.False(viewModel.ExportMap);
		Assert.True(viewModel.ExportObj);
		Assert.Contains("MAP (Valve 220) is for GoldSrc", viewModel.ProfileNote);

		viewModel.ExportMap = true;
		Assert.False(viewModel.ExportMap);
	}

	[Theory]
	[InlineData(MapTarget.Sven, true, false, false, false, true)]
	[InlineData(MapTarget.Cs16, true, false, false, false, true)]
	[InlineData(MapTarget.Hl2, false, true, false, true, false)]
	public void Settings_IncompatibleFormat_IsReplacedByProfileFamilyFormat(
		MapTarget profile,
		bool savedVmf,
		bool savedMap,
		bool savedObj,
		bool expectedVmf,
		bool expectedMap)
	{
		var store = new FakeSettingsStore(new AppSettings
		{
			Profile = profile,
			ExportVmf = savedVmf,
			ExportMap = savedMap,
			ExportObj = savedObj
		});

		MainWindowViewModel viewModel = CreateViewModel(store: store);

		Assert.Equal(expectedVmf, viewModel.ExportVmf);
		Assert.Equal(expectedMap, viewModel.ExportMap);
		Assert.Equal(savedObj, viewModel.ExportObj);
		Assert.Equal(expectedVmf, store.Current.ExportVmf);
		Assert.Equal(expectedMap, store.Current.ExportMap);
	}

	[Theory]
	[InlineData(MapTarget.Sven)]
	[InlineData(MapTarget.Hl2)]
	public void Settings_ValidObjOnlySelection_IsPreserved(MapTarget profile)
	{
		var store = new FakeSettingsStore(new AppSettings
		{
			Profile = profile,
			ExportVmf = false,
			ExportMap = false,
			ExportObj = true
		});

		MainWindowViewModel viewModel = CreateViewModel(store: store);

		Assert.False(viewModel.ExportVmf);
		Assert.False(viewModel.ExportMap);
		Assert.True(viewModel.ExportObj);
		Assert.Equal(0, store.SaveCount);
	}

	[Fact]
	public async Task Export_CounterStrikeProfile_UsesMapAndNormalizesLegacyVmfSelection()
	{
		var settings = new AppSettings { Profile = MapTarget.Cs16, ExportVmf = true, ExportMap = true };
		(MainWindowViewModel viewModel, _, _, TempDirectory temp, _) = await OpenSimpleAsync(settings: settings);
		using (temp)
		{
			Assert.False(viewModel.SupportsVmf);
			Assert.True(viewModel.SupportsMap);
			Assert.False(viewModel.ExportVmf);
			Assert.True(viewModel.ExportMap);
			Assert.Contains("VMF is for the hl2", viewModel.ProfileNote);

			await viewModel.ExportCommand.ExecuteAsync(null);

			ResultItem result = Assert.Single(viewModel.Results);
			Assert.Equal("MAP", result.FormatLabel);
			Assert.Contains("(cs16)", result.Summary);
			Assert.False(File.Exists(Path.Combine(temp.Path, "building.vmf")));
			Assert.False(File.Exists(Path.Combine(temp.Path, "building.obj")));
			string map = File.ReadAllText(Path.Combine(temp.Path, "building.map"));
			Assert.Contains("// Game: Counter-Strike", map);
			Assert.Contains("\"classname\" \"info_player_deathmatch\"", map);
		}
	}

	[Fact]
	public async Task Export_ExistingFiles_PromptsAndRememberedChoiceSkipsLaterPrompts()
	{
		(MainWindowViewModel viewModel, FakeDialogService dialogs, FakeSettingsStore store, TempDirectory temp, _) = await OpenSimpleAsync();
		using (temp)
		{
			await viewModel.ExportCommand.ExecuteAsync(null);
			string vmfPath = Path.Combine(temp.Path, "building.vmf");
			Assert.True(File.Exists(vmfPath));

			File.WriteAllText(vmfPath, "sentinel");
			dialogs.OverwriteDecisions.Enqueue(new OverwriteDecision(true, true));
			await viewModel.ExportCommand.ExecuteAsync(null);

			Assert.Equal(1, dialogs.ConfirmCalls);
			Assert.Contains("building.vmf", Assert.Single(dialogs.OverwriteMessages));
			Assert.True(store.Current.RememberOverwrite);
			Assert.Contains("Always overwrite", viewModel.OverwriteMemoryText);
			Assert.DoesNotContain("sentinel", File.ReadAllText(vmfPath));

			File.WriteAllText(vmfPath, "sentinel2");
			await viewModel.ExportCommand.ExecuteAsync(null);
			Assert.Equal(1, dialogs.ConfirmCalls);
			Assert.DoesNotContain("sentinel2", File.ReadAllText(vmfPath));

			viewModel.ResetRememberedOverwriteCommand.Execute(null);
			Assert.Null(store.Current.RememberOverwrite);
			Assert.False(viewModel.CanResetOverwriteMemory);
			Assert.Contains("Ask every time", viewModel.OverwriteMemoryText);

			File.WriteAllText(vmfPath, "sentinel3");
			dialogs.OverwriteDecisions.Enqueue(new OverwriteDecision(false, false));
			await viewModel.ExportCommand.ExecuteAsync(null);
			Assert.Equal(2, dialogs.ConfirmCalls);
			Assert.Equal("sentinel3", File.ReadAllText(vmfPath));
		}
	}

	[Fact]
	public async Task Export_RememberedNeverOverwrite_CancelsWithoutPromptUntilReset()
	{
		(MainWindowViewModel viewModel, FakeDialogService dialogs, FakeSettingsStore store, TempDirectory temp, _) = await OpenSimpleAsync();
		using (temp)
		{
			await viewModel.ExportCommand.ExecuteAsync(null);
			string vmfPath = Path.Combine(temp.Path, "building.vmf");
			File.WriteAllText(vmfPath, "sentinel");
			dialogs.OverwriteDecisions.Enqueue(new OverwriteDecision(false, true));
			await viewModel.ExportCommand.ExecuteAsync(null);

			Assert.Equal(1, dialogs.ConfirmCalls);
			Assert.False(store.Current.RememberOverwrite);
			Assert.Contains("Never overwrite", viewModel.OverwriteMemoryText);
			Assert.Equal("sentinel", File.ReadAllText(vmfPath));
			Assert.Contains("existing files were kept", viewModel.StatusMessage);

			await viewModel.ExportCommand.ExecuteAsync(null);
			Assert.Equal(1, dialogs.ConfirmCalls);
			Assert.Equal("sentinel", File.ReadAllText(vmfPath));

			viewModel.ResetRememberedOverwriteCommand.Execute(null);
			dialogs.OverwriteDecisions.Enqueue(new OverwriteDecision(false, false));
			await viewModel.ExportCommand.ExecuteAsync(null);
			Assert.Equal(2, dialogs.ConfirmCalls);
			Assert.Equal("sentinel", File.ReadAllText(vmfPath));
		}
	}

	[Fact]
	public async Task Analyze_WorldLimit_ShowsErrorAndSuggestedScaleCanBeApplied()
	{
		(MainWindowViewModel viewModel, _, _, TempDirectory temp, _) = await OpenSimpleAsync();
		using (temp)
		{
			viewModel.ScaleText = "2000";
			await viewModel.WaitForAnalysisAsync();

			Assert.False(viewModel.CanExport);
			Assert.NotNull(viewModel.Preview);
			IssueItem issue = Assert.Single(viewModel.Issues, item => item.Code == "world.limit");
			Assert.Equal(IssueSeverity.Error, issue.Severity);
			Assert.True(issue.HasSuggestedScale);
			double suggested = issue.SuggestedScale!.Value;
			Assert.InRange(suggested, 1, 1999);
			Assert.NotNull(issue.ApplySuggestedScaleCommand);

			issue.ApplySuggestedScaleCommand!.Execute(null);
			await viewModel.WaitForAnalysisAsync();

			Assert.Equal(suggested.ToString("0.###", CultureInfo.InvariantCulture), viewModel.ScaleText);
			Assert.DoesNotContain(viewModel.Issues, item => item.Severity == IssueSeverity.Error);
			Assert.True(viewModel.CanExport);
		}
	}

	[Fact]
	public async Task Analyze_InvalidScale_DisablesExport()
	{
		(MainWindowViewModel viewModel, _, _, TempDirectory temp, _) = await OpenSimpleAsync();
		using (temp)
		{
			viewModel.ScaleText = "abc";
			await viewModel.WaitForAnalysisAsync();

			Assert.False(viewModel.CanExport);
			IssueItem issue = Assert.Single(viewModel.Issues);
			Assert.Equal("options.invalid", issue.Code);
			Assert.Equal(IssueSeverity.Error, issue.Severity);
		}
	}

	[Fact]
	public async Task Analyze_ObjOnly_IgnoresWorldLimitAndExportsObj()
	{
		(MainWindowViewModel viewModel, _, _, TempDirectory temp, _) = await OpenSimpleAsync();
		using (temp)
		{
			viewModel.ExportVmf = false;
			viewModel.ExportObj = true;
			viewModel.ScaleText = "2000";
			await viewModel.WaitForAnalysisAsync();

			Assert.DoesNotContain(viewModel.Issues, item => item.Code == "world.limit");
			Assert.True(viewModel.CanExport);

			await viewModel.ExportCommand.ExecuteAsync(null);

			ResultItem result = Assert.Single(viewModel.Results);
			Assert.Equal("OBJ", result.FormatLabel);
			Assert.True(File.Exists(Path.Combine(temp.Path, "building.obj")));
			Assert.True(File.Exists(Path.Combine(temp.Path, "building.mtl")));
			Assert.False(File.Exists(Path.Combine(temp.Path, "building.vmf")));
			Assert.False(File.Exists(Path.Combine(temp.Path, "building.map")));
		}
	}

	[Fact]
	public async Task BrowseOutputDirectory_UpdatesDirectory()
	{
		(MainWindowViewModel viewModel, FakeDialogService dialogs, _, TempDirectory temp, _) = await OpenSimpleAsync();
		using (temp)
		{
			string next = temp.File("exports");
			dialogs.NextDirectory = next;

			await viewModel.BrowseOutputDirectoryCommand.ExecuteAsync(null);

			Assert.Equal(1, dialogs.PickDirectoryCalls);
			Assert.Equal(Path.GetFullPath(next), Path.GetFullPath(viewModel.OutputDirectory));
			Assert.Contains("Output directory", viewModel.StatusMessage);
		}
	}

	[Fact]
	public async Task CancelActive_CancelsRunningAnalysis()
	{
		using var temp = new TempDirectory();
		string input = temp.File("building.osm");
		File.WriteAllText(input, TestHelpers.SimpleOsm);
		var dialogs = new FakeDialogService { NextOpenPath = input };
		var controlled = new ControlledConversionService();
		MainWindowViewModel viewModel = CreateViewModel(controlled, dialogs: dialogs);
		await viewModel.OpenFileCommand.ExecuteAsync(null);

		controlled.BlockAnalysis = true;
		viewModel.ScaleText = "2";
		await controlled.AnalysisStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
		Assert.True(viewModel.IsAnalyzing);

		viewModel.CancelActiveCommand.Execute(null);
		await viewModel.WaitForAnalysisAsync();

		Assert.False(viewModel.IsAnalyzing);
		Assert.Equal("Analysis cancelled.", viewModel.StatusMessage);
	}

	[Fact]
	public async Task CancelActive_CancelsRunningLoad()
	{
		using var temp = new TempDirectory();
		string input = temp.File("building.osm");
		File.WriteAllText(input, TestHelpers.SimpleOsm);
		var dialogs = new FakeDialogService { NextOpenPath = input };
		var controlled = new ControlledConversionService { BlockLoad = true };
		MainWindowViewModel viewModel = CreateViewModel(controlled, dialogs: dialogs);

		Task openTask = viewModel.OpenFileCommand.ExecuteAsync(null);
		await controlled.LoadStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
		Assert.True(viewModel.IsLoading);

		viewModel.CancelActiveCommand.Execute(null);
		await openTask;

		Assert.False(viewModel.IsLoading);
		Assert.False(viewModel.HasMap);
		Assert.Equal("Loading cancelled.", viewModel.StatusMessage);
	}

	[Fact]
	public async Task CompileAfterExport_AddsBspAndLaunchUsesCompiledProfileAndOverrides()
	{
		using var temp = new TempDirectory();
		string common = Path.Combine(temp.Path, "Steam", "steamapps", "common");
		Directory.CreateDirectory(common);
		string executable = Path.Combine(temp.Path, "custom", "hl.exe");
		Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
		File.WriteAllText(executable, "placeholder");
		var launcher = new RecordingGameLauncher();
		var settings = new AppSettings
		{
			Profile = MapTarget.Cs16,
			ExportVmf = false,
			ExportMap = true,
			CompileAfterExport = true,
			GameCommonDirectory = common,
			GameDirectory = Path.Combine(common, "Half-Life", "cstrike"),
			GameExecutablePath = executable
		};
		(MainWindowViewModel viewModel, _, _, TempDirectory openedTemp, _) = await OpenSimpleAsync(
			settings: settings,
			compiler: new FakeCompilationService(),
			gameLauncher: launcher);
		using (openedTemp)
		{
			await viewModel.ExportCommand.ExecuteAsync(null);

			Assert.True(viewModel.HasCompiledMap);
			Assert.Contains(viewModel.Results, item => item.IsBsp && item.Target == MapTarget.Cs16);
			viewModel.SelectedProfile = MainWindowViewModel.AllProfiles.Single(profile => profile.Target == MapTarget.Hl2);
			await viewModel.WaitForAnalysisAsync();
			viewModel.LaunchCompiledMapCommand.Execute(null);
			Assert.Equal(MapTarget.Cs16, launcher.Target);
			Assert.Equal(common, launcher.CommonDirectory);
			Assert.Equal(settings.GameDirectory, launcher.GameDirectory);
			Assert.Equal(executable, launcher.ExecutableOverride);
			Assert.EndsWith("building.bsp", launcher.BspPath!, StringComparison.OrdinalIgnoreCase);
			Assert.Contains("Launched", viewModel.StatusMessage);
		}
	}

	[Fact]
	public async Task LaunchCompiledMap_ReportsLaunchErrors()
	{
		using var temp = new TempDirectory();
		var launcher = new RecordingGameLauncher { ThrowOnLaunch = true };
		(MainWindowViewModel viewModel, _, _, TempDirectory openedTemp, _) = await OpenSimpleAsync(
			settings: new AppSettings { CompileAfterExport = true, GameCommonDirectory = temp.Path },
			compiler: new FakeCompilationService(),
			gameLauncher: launcher);
		using (openedTemp)
		{
			await viewModel.ExportCommand.ExecuteAsync(null);
			viewModel.LaunchCompiledMapCommand.Execute(null);

			Assert.Contains(viewModel.Issues, item => item.Code == "launch.failed");
			Assert.Contains("fake launch failure", viewModel.StatusMessage);
		}
	}

	[Fact]
	public async Task CompileAfterExport_BlankThreadsUsesAllAvailableProcessors()
	{
		var compiler = new FakeCompilationService();
		var settings = new AppSettings
		{
			Profile = MapTarget.Cs16,
			ExportVmf = false,
			ExportMap = true,
			CompileAfterExport = true,
			CompileThreadsText = string.Empty
		};
		(MainWindowViewModel viewModel, _, _, TempDirectory openedTemp, _) = await OpenSimpleAsync(
			settings: settings,
			compiler: compiler);
		using (openedTemp)
		{
			await viewModel.ExportCommand.ExecuteAsync(null);

			Assert.NotNull(compiler.LastOptions);
			Assert.Equal(0, compiler.LastOptions!.Threads);
			Assert.Equal(Math.Max(1, Environment.ProcessorCount), compiler.LastOptions.EffectiveThreads);
			Assert.Equal(Math.Max(1, Environment.ProcessorCount), compiler.LastPlan!.EffectiveThreads);
		}
	}

	[Fact]
	public async Task CompileAfterExport_PassesConfiguredThreadsToCompilerPlan()
	{
		var compiler = new FakeCompilationService();
		var settings = new AppSettings
		{
			Profile = MapTarget.Cs16,
			ExportVmf = false,
			ExportMap = true,
			CompileAfterExport = true,
			CompileThreadsText = " 4 "
		};
		(MainWindowViewModel viewModel, _, _, TempDirectory openedTemp, _) = await OpenSimpleAsync(
			settings: settings,
			compiler: compiler);
		using (openedTemp)
		{
			await viewModel.ExportCommand.ExecuteAsync(null);

			Assert.NotNull(compiler.LastOptions);
			Assert.Equal(4, compiler.LastOptions!.Threads);
			Assert.Equal(4, compiler.LastPlan!.EffectiveThreads);
		}
	}

	[Fact]
	public async Task CompileAfterExport_InvalidThreadsReportsIssueAndWritesNothing()
	{
		var compiler = new FakeCompilationService();
		var settings = new AppSettings
		{
			Profile = MapTarget.Cs16,
			ExportVmf = false,
			ExportMap = true,
			CompileAfterExport = true,
			CompileThreadsText = "0"
		};
		(MainWindowViewModel viewModel, _, _, TempDirectory openedTemp, string input) = await OpenSimpleAsync(
			settings: settings,
			compiler: compiler);
		using (openedTemp)
		{
			await viewModel.ExportCommand.ExecuteAsync(null);

			Assert.Contains(viewModel.Issues, issue => issue.Code == "threads.invalid");
			Assert.Null(compiler.LastOptions);
			Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(input)!, "building.map")));
		}
	}

	[Fact]
	public async Task CancelActive_CancelsRunningExport()
	{
		using var temp = new TempDirectory();
		string input = temp.File("building.osm");
		File.WriteAllText(input, TestHelpers.SimpleOsm);
		var dialogs = new FakeDialogService { NextOpenPath = input };
		var controlled = new ControlledConversionService();
		MainWindowViewModel viewModel = CreateViewModel(controlled, dialogs: dialogs);
		await viewModel.OpenFileCommand.ExecuteAsync(null);
		controlled.BlockExport = true;

		Task exportTask = viewModel.ExportCommand.ExecuteAsync(null);
		await controlled.ExportStarted.Task.WaitAsync(TimeSpan.FromSeconds(10));
		Assert.True(viewModel.IsExporting);

		viewModel.CancelActiveCommand.Execute(null);
		await exportTask;

		Assert.False(viewModel.IsExporting);
		Assert.Equal("Export cancelled.", viewModel.StatusMessage);
		Assert.False(File.Exists(Path.Combine(temp.Path, "building.vmf")));
	}

	[Fact]
	public void TilingSettings_LoadPersistAndFollowProfileRestrictions()
	{
		var store = new FakeSettingsStore(new AppSettings
		{
			Profile = MapTarget.Sven,
			ExportVmf = false,
			ExportMap = true,
			TileEnabled = true,
			TileMaxFacesText = "2500",
			LinkCampaign = true
		});
		MainWindowViewModel viewModel = CreateViewModel(store: store);

		Assert.True(viewModel.TileEnabled);
		Assert.Equal("2500", viewModel.TileMaxFacesText);
		Assert.True(viewModel.LinkCampaign);
		Assert.True(viewModel.CanLinkCampaign);

		viewModel.TileMaxFacesText = "3000";
		viewModel.LinkCampaign = false;
		Assert.Equal("3000", store.Current.TileMaxFacesText);
		Assert.False(store.Current.LinkCampaign);

		viewModel.SelectedProfile = MainWindowViewModel.AllProfiles.Single(profile => profile.Target == MapTarget.Hl2);
		Assert.False(viewModel.CanLinkCampaign);
		Assert.False(viewModel.LinkCampaign);
		Assert.False(store.Current.LinkCampaign);
	}

	[Fact]
	public async Task TiledExport_SplitsBuildingsLinksCampaignAndCompilesEachTile()
	{
		using var temp = new TempDirectory();
		string input = temp.File("city.osm");
		File.WriteAllText(input, TestHelpers.OsmWithBuildings(new[]
		{
			(0.0005, 0.0005, 0.0002, 10.0),
			(0.0005, 0.0015, 0.0002, 12.0),
			(0.0015, 0.0005, 0.0002, 14.0),
			(0.0015, 0.0015, 0.0002, 16.0)
		}));
		var dialogs = new FakeDialogService { NextOpenPath = input };
		var settings = new AppSettings
		{
			Profile = MapTarget.Sven,
			ExportVmf = false,
			ExportMap = true,
			ExportObj = false,
			TileEnabled = true,
			TileMaxFacesText = "44",
			LinkCampaign = true,
			CompileAfterExport = true
		};
		MainWindowViewModel viewModel = CreateViewModel(
			store: new FakeSettingsStore(settings),
			dialogs: dialogs,
			compiler: new FakeCompilationService());

		await viewModel.OpenFileCommand.ExecuteAsync(null);
		await viewModel.ExportCommand.ExecuteAsync(null);

		Assert.DoesNotContain(viewModel.Issues, issue => issue.Severity == IssueSeverity.Error);
		Assert.False(File.Exists(Path.Combine(temp.Path, "city.map")));
		string manifestPath = Path.Combine(temp.Path, "city.tiles.json");
		Assert.True(File.Exists(manifestPath));
		string manifest = File.ReadAllText(manifestPath);
		Assert.Contains("\"source\": \"city.osm\"", manifest);
		Assert.Contains("\"linked\": true", manifest);

		for (int index = 1; index <= 4; index++)
		{
			string suffix = $"city_tile_{index:000}";
			Assert.True(File.Exists(Path.Combine(temp.Path, suffix + ".map")), $"Missing {suffix}.map");
			Assert.True(File.Exists(Path.Combine(temp.Path, suffix + ".bsp")), $"Missing {suffix}.bsp");
			Assert.Contains($"\"name\": \"tile_{index:000}\"", manifest);
		}

		string[] maps = Directory.GetFiles(temp.Path, "city_tile_*.map");
		Assert.Equal(4, maps.Length);
		string allMaps = string.Join("\n", maps.Select(File.ReadAllText));
		Assert.Contains("\"classname\" \"trigger_changelevel\"", allMaps);
		Assert.Contains("\"classname\" \"info_landmark\"", allMaps);

		Assert.Equal(4, viewModel.Results.Count(result => result.IsBsp));
		Assert.Contains("4 tiles", viewModel.StatusMessage);
		Assert.Contains("compiled 4 BSPs", viewModel.StatusMessage);
		Assert.True(viewModel.HasCompiledMap);
	}

	[Fact]
	public async Task TiledExport_InvalidFaceBudget_ReportsIssueAndWritesNothing()
	{
		var settings = new AppSettings
		{
			Profile = MapTarget.Hl2,
			ExportVmf = true,
			ExportMap = false,
			TileEnabled = true,
			TileMaxFacesText = "36"
		};
		(MainWindowViewModel viewModel, _, _, TempDirectory temp, _) = await OpenSimpleAsync(settings: settings);
		using (temp)
		{
			await viewModel.ExportCommand.ExecuteAsync(null);

			Assert.Contains(viewModel.Issues, issue => issue.Code == "tiles.invalid-budget");
			Assert.Contains("Tiling setup failed", viewModel.StatusMessage);
			Assert.Empty(viewModel.Results);
			Assert.False(File.Exists(Path.Combine(temp.Path, "building.vmf")));
			Assert.False(File.Exists(Path.Combine(temp.Path, "building.tiles.json")));
		}
	}

	[Fact]
	public async Task TiledExport_CampaignLinkingRequiresZeroRotation()
	{
		var settings = new AppSettings
		{
			Profile = MapTarget.Sven,
			ExportVmf = false,
			ExportMap = true,
			TileEnabled = true,
			TileMaxFacesText = "100",
			LinkCampaign = true,
			RotationText = "15"
		};
		(MainWindowViewModel viewModel, _, _, TempDirectory temp, _) = await OpenSimpleAsync(settings: settings);
		using (temp)
		{
			await viewModel.ExportCommand.ExecuteAsync(null);

			Assert.Contains(viewModel.Issues, issue => issue.Code == "tiles.link-rotation");
			Assert.Contains("Tiling setup failed", viewModel.StatusMessage);
			Assert.False(File.Exists(Path.Combine(temp.Path, "building.map")));
		}
	}
}
