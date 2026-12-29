using Osm2ValveMaps.Core.Acquisition;
using Osm2ValveMaps.Gui.ViewModels;

namespace Osm2ValveMaps.Tests;

public class MapDataViewModelTests
{
	private static MapDataViewModel Create(
		StubAcquisitionService service,
		FakeDialogService? dialogs = null,
		string? directory = null,
		string? name = null) =>
		new(service, dialogs ?? new FakeDialogService(), directory, name);

	[Fact]
	public async Task Search_SelectingFirstResult_FillsBoundingBoxAndSummary()
	{
		var service = new StubAcquisitionService
		{
			Search = (_, _) => Task.FromResult<IReadOnlyList<PlaceSearchResult>>(
				[new PlaceSearchResult("Budapest, Hungary", 47.5, 19.04)]),
		};
		MapDataViewModel vm = Create(service);
		vm.PlaceQuery = "Budapest";

		await vm.SearchCommand.ExecuteAsync(null);

		Assert.Single(vm.SearchResults);
		Assert.Equal("Budapest, Hungary", vm.SelectedPlace?.DisplayName);
		Assert.Contains("Selected area:", vm.BoundsSummary);
		Assert.Contains("3 km × 3 km", vm.BoundsSummary);
		Assert.False(vm.IsSearching);
		Assert.True(vm.CanDownload);
		Assert.True(vm.CanSearch);
		Assert.True(vm.CanEditInputs);
		Assert.Equal(string.Empty, vm.ErrorMessage);

		vm.RadiusKmText = "3";
		vm.ApplyRadiusCommand.Execute(null);
		Assert.Contains("6 km × 6 km", vm.BoundsSummary);
	}

	[Fact]
	public async Task Search_NoResults_ClearsPreviousStatusAndShowsError()
	{
		var service = new StubAcquisitionService
		{
			Search = (_, _) => Task.FromResult<IReadOnlyList<PlaceSearchResult>>([]),
		};
		MapDataViewModel vm = Create(service);
		vm.PlaceQuery = "Nowhere";

		await vm.SearchCommand.ExecuteAsync(null);

		Assert.Empty(vm.SearchResults);
		Assert.Null(vm.SelectedPlace);
		Assert.Contains("No places matched", vm.ErrorMessage);
		Assert.Equal(string.Empty, vm.StatusMessage);
		Assert.False(vm.HasStatus);
	}

	[Fact]
	public async Task Search_ErrorMessage_IsShownAndPreviousStatusCleared()
	{
		var service = new StubAcquisitionService
		{
			Search = (_, _) => Task.FromException<IReadOnlyList<PlaceSearchResult>>(
				new DataAcquisitionException("Nominatim is unavailable.")),
		};
		MapDataViewModel vm = Create(service);
		vm.PlaceQuery = "Budapest";

		await vm.SearchCommand.ExecuteAsync(null);

		Assert.Equal("Nominatim is unavailable.", vm.ErrorMessage);
		Assert.Equal(string.Empty, vm.StatusMessage);
		Assert.False(vm.IsSearching);
		Assert.True(vm.CanSearch);
	}

	[Fact]
	public async Task Search_EmptyQuery_ShowsValidationMessageWithoutCallingService()
	{
		int calls = 0;
		var service = new StubAcquisitionService { Search = (_, _) => { calls++; return Task.FromResult<IReadOnlyList<PlaceSearchResult>>([]); } };
		MapDataViewModel vm = Create(service);
		vm.PlaceQuery = "   ";

		await vm.SearchCommand.ExecuteAsync(null);

		Assert.Equal(0, calls);
		Assert.Contains("Enter a place", vm.ErrorMessage);
	}

	[Fact]
	public async Task Download_Success_SetsResultAndRaisesRequestClose()
	{
		var service = new StubAcquisitionService();
		DataDownloadRequest? received = null;
		service.Download = (request, _, _) =>
		{
			received = request;
			return Task.FromResult(new DataDownloadResult(
				Path.Combine(request.Directory, request.Name + ".osm"),
				Path.Combine(request.Directory, request.Name + ".overture.geojson"),
				5));
		};
		MapDataViewModel vm = Create(service, directory: @"C:\maps", name: "budapest");
		vm.MinLatText = "47.48";
		vm.MaxLatText = "47.52";
		vm.MinLonText = "19.02";
		vm.MaxLonText = "19.06";
		int closed = 0;
		vm.RequestClose += () => closed++;

		await vm.DownloadCommand.ExecuteAsync(null);

		Assert.NotNull(received);
		Assert.Equal(@"C:\maps", received!.Directory);
		Assert.Equal("budapest", received.Name);
		Assert.True(received.DownloadOsm);
		Assert.True(received.DownloadOverture);
		Assert.Equal(new GeoSelection(47.48, 47.52, 19.02, 19.06), received.Bounds);
		Assert.NotNull(vm.Result);
		Assert.Equal(5, vm.Result!.OvertureBuildingCount);
		Assert.Equal(100, vm.ProgressValue);
		Assert.Equal("Download complete.", vm.StatusMessage);
		Assert.Equal(string.Empty, vm.ErrorMessage);
		Assert.Equal(1, closed);
		Assert.False(vm.IsDownloading);
		Assert.False(vm.IsProgressIndeterminate);
	}

	[Fact]
	public async Task Download_MissingFolder_ShowsValidationWithoutCallingService()
	{
		int calls = 0;
		var service = new StubAcquisitionService();
		service.Download = (_, _, _) => { calls++; throw new InvalidOperationException("should not be called"); };
		MapDataViewModel vm = Create(service);
		vm.MinLatText = "47.48";
		vm.MaxLatText = "47.52";
		vm.MinLonText = "19.02";
		vm.MaxLonText = "19.06";

		await vm.DownloadCommand.ExecuteAsync(null);

		Assert.Equal(0, calls);
		Assert.Contains("output folder", vm.ErrorMessage);
		Assert.Null(vm.Result);
	}

	[Fact]
	public async Task Download_Cancel_ShowsCancelledErrorAndDoesNotClose()
	{
		var service = new StubAcquisitionService();
		var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		service.Download = async (_, _, ct) =>
		{
			started.SetResult();
			await Task.Delay(Timeout.Infinite, ct);
			throw new InvalidOperationException("unreachable");
		};
		MapDataViewModel vm = Create(service, directory: @"C:\maps");
		vm.MinLatText = "47.48";
		vm.MaxLatText = "47.52";
		vm.MinLonText = "19.02";
		vm.MaxLonText = "19.06";
		int closed = 0;
		vm.RequestClose += () => closed++;

		Task download = vm.DownloadCommand.ExecuteAsync(null);
		await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
		Assert.True(vm.IsDownloading);
		Assert.True(vm.CanCancel);
		Assert.False(vm.CanDownload);
		Assert.False(vm.CanClose);

		vm.CancelDownloadCommand.Execute(null);
		await download.WaitAsync(TimeSpan.FromSeconds(5));

		Assert.Contains("Download cancelled", vm.ErrorMessage);
		Assert.Equal(string.Empty, vm.StatusMessage);
		Assert.Null(vm.Result);
		Assert.Equal(0, closed);
		Assert.False(vm.IsDownloading);
		Assert.True(vm.CanDownload);
	}

	private sealed class StubAcquisitionService : IDataAcquisitionService
	{
		public Func<string, CancellationToken, Task<IReadOnlyList<PlaceSearchResult>>> Search { get; set; } =
			(_, _) => Task.FromResult<IReadOnlyList<PlaceSearchResult>>([]);

		public Func<DataDownloadRequest, IProgress<DataDownloadProgress>?, CancellationToken, Task<DataDownloadResult>> Download { get; set; } =
			(_, _, _) => Task.FromResult(new DataDownloadResult(null, null, 0));

		public Task<IReadOnlyList<PlaceSearchResult>> SearchPlacesAsync(string query, CancellationToken ct = default) =>
			Search(query, ct);

		public Task<DataDownloadResult> DownloadAsync(
			DataDownloadRequest request,
			IProgress<DataDownloadProgress>? progress = null,
			CancellationToken ct = default) =>
			Download(request, progress, ct);
	}
}
