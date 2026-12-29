using Osm2ValveMaps.Core;
using Osm2ValveMaps.Core.Acquisition;
using Osm2ValveMaps.Gui.Services;
using Osm2ValveMaps.Gui.ViewModels;

namespace Osm2ValveMaps.Tests;

public class GuiDataAcquisitionTests
{
	private const string OvertureGeoJson = """
		{"type":"FeatureCollection","features":[
		  {"type":"Feature","id":"existing","properties":{"height":30,"num_floors":8},
		   "geometry":{"type":"Polygon","coordinates":[[[0,0],[0.0001,0],[0.0001,0.0001],[0,0.0001],[0,0]]]}},
		  {"type":"Feature","id":"extra","properties":{"height":12,"num_floors":3},
		   "geometry":{"type":"Polygon","coordinates":[[[0.0005,0.0005],[0.0007,0.0005],[0.0007,0.0007],[0.0005,0.0007],[0.0005,0.0005]]]}}
		]}
		""";

	[Fact]
	public async Task GetMapData_DownloadsBothSources_LoadsOsmAndEnrichesWithOverture()
	{
		using var temp = new TempDirectory();
		var dataService = new FileWritingDataService(Osm: TestHelpers.SimpleOsm, Overture: OvertureGeoJson);
		var dialogs = new FakeDialogService();
		var store = new FakeSettingsStore();
		var vm = new MainWindowViewModel(new ConversionService(), store, dialogs, TimeSpan.Zero, dataService: dataService);
		dialogs.OnShowGetMapData = dialog =>
		{
			PopulateDownload(dialog, temp.Path, "map", downloadOsm: true, downloadOverture: true);
			dialog.DownloadCommand.ExecuteAsync(null).GetAwaiter().GetResult();
		};

		await vm.GetMapDataCommand.ExecuteAsync(null);

		Assert.Equal(1, dialogs.GetMapDataCalls);
		Assert.Equal(1, dataService.DownloadCalls);
		Assert.True(vm.HasMap);
		Assert.Equal(Path.Combine(temp.Path, "map.osm"), vm.InputPath);
		Assert.Equal(Path.Combine(temp.Path, "map.overture.geojson"), vm.OverturePath);
		Assert.True(vm.HasOverture);
		Assert.Equal("map.overture.geojson", vm.OvertureFileName);
		Assert.Equal(temp.Path, vm.OutputDirectory);
		Assert.Equal(vm.OverturePath, store.Current.OverturePath);
		Assert.Contains("Buildings: 2", vm.MapDetails);
	}

	[Fact]
	public async Task GetMapData_OvertureOnly_IsAppliedWhenOsmIsOpenedLater()
	{
		using var temp = new TempDirectory();
		var dataService = new FileWritingDataService(Osm: null, Overture: OvertureGeoJson);
		var dialogs = new FakeDialogService();
		var store = new FakeSettingsStore();
		var vm = new MainWindowViewModel(new ConversionService(), store, dialogs, TimeSpan.Zero, dataService: dataService);
		dialogs.OnShowGetMapData = dialog =>
		{
			PopulateDownload(dialog, temp.Path, "map", downloadOsm: false, downloadOverture: true);
			dialog.DownloadCommand.ExecuteAsync(null).GetAwaiter().GetResult();
		};

		await vm.GetMapDataCommand.ExecuteAsync(null);

		Assert.False(vm.HasMap);
		Assert.Equal(Path.Combine(temp.Path, "map.overture.geojson"), vm.OverturePath);
		Assert.Contains("Open an OSM file", vm.StatusMessage);

		string osmPath = Path.Combine(temp.Path, "later.osm");
		await File.WriteAllTextAsync(osmPath, TestHelpers.SimpleOsm);
		dialogs.NextOpenPath = osmPath;
		await vm.OpenFileCommand.ExecuteAsync(null);

		Assert.True(vm.HasMap);
		Assert.Contains("Buildings: 2", vm.MapDetails);
	}

	[Fact]
	public async Task ChooseAndClearOvertureFile_ReappliesAndRestoresBaseMap()
	{
		using var temp = new TempDirectory();
		string osmPath = Path.Combine(temp.Path, "building.osm");
		await File.WriteAllTextAsync(osmPath, TestHelpers.SimpleOsm);
		string overturePath = Path.Combine(temp.Path, "buildings.overture.geojson");
		await File.WriteAllTextAsync(overturePath, OvertureGeoJson);
		var dialogs = new FakeDialogService { NextOpenPath = osmPath, NextOverturePath = overturePath };
		var vm = new MainWindowViewModel(new ConversionService(), new FakeSettingsStore(), dialogs, TimeSpan.Zero);

		await vm.OpenFileCommand.ExecuteAsync(null);
		Assert.Contains("Buildings: 1", vm.MapDetails);

		await vm.ChooseOvertureFileCommand.ExecuteAsync(null);
		await WaitUntilAsync(() => vm.MapDetails.Contains("Buildings: 2", StringComparison.Ordinal));

		Assert.True(vm.HasOverture);
		Assert.Equal("buildings.overture.geojson", vm.OvertureFileName);
		Assert.Equal(temp.Path, dialogs.LastOvertureStartDirectory);

		vm.ClearOvertureFileCommand.Execute(null);
		await WaitUntilAsync(() => vm.MapDetails.Contains("Buildings: 1", StringComparison.Ordinal));

		Assert.False(vm.HasOverture);
		Assert.Equal(string.Empty, vm.OverturePath);
		Assert.Equal("No Overture file selected", vm.OvertureFileName);
	}

	[Fact]
	public async Task GetMapData_WhenDownloadFails_KeepsExistingMapAndReportsError()
	{
		using var temp = new TempDirectory();
		string osmPath = Path.Combine(temp.Path, "building.osm");
		await File.WriteAllTextAsync(osmPath, TestHelpers.SimpleOsm);
		var dataService = new FileWritingDataService(Osm: null, Overture: null)
		{
			Failure = new DataAcquisitionException("Overpass is busy."),
		};
		var dialogs = new FakeDialogService { NextOpenPath = osmPath };
		var vm = new MainWindowViewModel(new ConversionService(), new FakeSettingsStore(), dialogs, TimeSpan.Zero, dataService: dataService);
		await vm.OpenFileCommand.ExecuteAsync(null);
		MapDataViewModel? shownDialog = null;
		dialogs.OnShowGetMapData = dialog =>
		{
			shownDialog = dialog;
			PopulateDownload(dialog, temp.Path, "map", downloadOsm: true, downloadOverture: true);
			dialog.DownloadCommand.ExecuteAsync(null).GetAwaiter().GetResult();
		};

		await vm.GetMapDataCommand.ExecuteAsync(null);

		Assert.True(vm.HasMap);
		Assert.Equal(osmPath, vm.InputPath);
		Assert.Equal(string.Empty, vm.OverturePath);
		Assert.NotNull(shownDialog);
		Assert.Equal("Overpass is busy.", shownDialog!.ErrorMessage);
		Assert.Null(shownDialog.Result);
		Assert.False(shownDialog.IsDownloading);
	}

	private static void PopulateDownload(MapDataViewModel dialog, string directory, string name, bool downloadOsm, bool downloadOverture)
	{
		dialog.MinLatText = "0";
		dialog.MaxLatText = "0.0008";
		dialog.MinLonText = "0";
		dialog.MaxLonText = "0.0008";
		dialog.OutputDirectory = directory;
		dialog.FileName = name;
		dialog.DownloadOsm = downloadOsm;
		dialog.DownloadOverture = downloadOverture;
	}

	private static async Task WaitUntilAsync(Func<bool> condition)
	{
		DateTime deadline = DateTime.UtcNow.AddSeconds(10);
		while (!condition())
		{
			if (DateTime.UtcNow > deadline)
				throw new TimeoutException("Timed out waiting for the view model to apply Overture buildings.");
			await Task.Delay(15);
		}
	}

	private sealed class FileWritingDataService(string? Osm, string? Overture) : IDataAcquisitionService
	{
		public Exception? Failure { get; set; }
		public int DownloadCalls { get; private set; }

		public Task<IReadOnlyList<PlaceSearchResult>> SearchPlacesAsync(string query, CancellationToken ct = default) =>
			Task.FromResult<IReadOnlyList<PlaceSearchResult>>([]);

		public async Task<DataDownloadResult> DownloadAsync(
			DataDownloadRequest request,
			IProgress<DataDownloadProgress>? progress = null,
			CancellationToken ct = default)
		{
			DownloadCalls++;
			progress?.Report(new DataDownloadProgress("Downloading...", 0.5));
			if (Failure is not null)
				throw Failure;
			Directory.CreateDirectory(request.Directory);
			string? osmPath = null;
			string? overturePath = null;
			if (request.DownloadOsm && Osm is not null)
			{
				osmPath = Path.Combine(request.Directory, request.Name + ".osm");
				await File.WriteAllTextAsync(osmPath, Osm, ct);
			}
			if (request.DownloadOverture && Overture is not null)
			{
				overturePath = Path.Combine(request.Directory, request.Name + ".overture.geojson");
				await File.WriteAllTextAsync(overturePath, Overture, ct);
			}
			int count = Overture is null ? 0 : 2;
			progress?.Report(new DataDownloadProgress("Download complete.", 1.0));
			return new DataDownloadResult(osmPath, overturePath, count);
		}
	}
}
