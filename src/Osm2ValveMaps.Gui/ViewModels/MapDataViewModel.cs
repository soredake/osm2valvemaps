using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Osm2ValveMaps.Core.Acquisition;
using Osm2ValveMaps.Gui.Services;

namespace Osm2ValveMaps.Gui.ViewModels;

/// <summary>State and commands for the Get Map Data dialog: place search, bounding box, and download.</summary>
public partial class MapDataViewModel : ObservableObject
{
	private readonly IDataAcquisitionService _service;
	private readonly IDialogService _dialogs;
	private CancellationTokenSource? _searchCts;
	private CancellationTokenSource? _downloadCts;
	private bool _applyingPlace;

	public MapDataViewModel(
		IDataAcquisitionService service,
		IDialogService dialogs,
		string? initialDirectory = null,
		string? initialName = null)
	{
		_service = service ?? throw new ArgumentNullException(nameof(service));
		_dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
		OutputDirectory = string.IsNullOrWhiteSpace(initialDirectory) ? string.Empty : initialDirectory.Trim();
		if (!string.IsNullOrWhiteSpace(initialName))
			FileName = initialName.Trim();
		UpdateBoundsSummary();
	}

	/// <summary>Raised when the dialog should close (download finished or Close was pressed).</summary>
	public event Action? RequestClose;

	public ObservableCollection<PlaceSearchResult> SearchResults { get; } = [];

	[ObservableProperty]
	public partial string PlaceQuery { get; set; } = string.Empty;

	[ObservableProperty]
	public partial PlaceSearchResult? SelectedPlace { get; set; }

	[ObservableProperty]
	public partial string RadiusKmText { get; set; } = "1.5";

	[ObservableProperty]
	public partial string MinLatText { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string MaxLatText { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string MinLonText { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string MaxLonText { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string BoundsSummary { get; set; } = string.Empty;

	[ObservableProperty]
	public partial bool DownloadOsm { get; set; } = true;

	[ObservableProperty]
	public partial bool DownloadOverture { get; set; } = true;

	[ObservableProperty]
	public partial string OutputDirectory { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string FileName { get; set; } = "map";

	[ObservableProperty]
	public partial string StatusMessage { get; set; } = string.Empty;

	[ObservableProperty]
	public partial string ErrorMessage { get; set; } = string.Empty;

	[ObservableProperty]
	public partial double ProgressValue { get; set; }

	[ObservableProperty]
	public partial bool IsProgressIndeterminate { get; set; }

	[ObservableProperty]
	public partial bool IsSearching { get; set; }

	[ObservableProperty]
	public partial bool IsDownloading { get; set; }

	/// <summary>The downloaded files; null until a download completes successfully.</summary>
	public DataDownloadResult? Result { get; private set; }

	public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
	public bool HasStatus => !string.IsNullOrEmpty(StatusMessage);
	public bool CanSearch => !IsSearching && !IsDownloading;
	public bool CanDownload => !IsSearching && !IsDownloading;
	public bool CanBrowse => !IsSearching && !IsDownloading;
	public bool CanEditInputs => !IsSearching && !IsDownloading;
	public bool CanClose => !IsDownloading;
	public bool CanCancel => IsDownloading;

	partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasError));
	partial void OnStatusMessageChanged(string value) => OnPropertyChanged(nameof(HasStatus));

	partial void OnIsSearchingChanged(bool value) => NotifyBusyState();
	partial void OnIsDownloadingChanged(bool value) => NotifyBusyState();

	partial void OnMinLatTextChanged(string value) => UpdateBoundsSummary();
	partial void OnMaxLatTextChanged(string value) => UpdateBoundsSummary();
	partial void OnMinLonTextChanged(string value) => UpdateBoundsSummary();
	partial void OnMaxLonTextChanged(string value) => UpdateBoundsSummary();

	partial void OnSelectedPlaceChanged(PlaceSearchResult? value)
	{
		if (_applyingPlace || value is null)
			return;
		ApplyPlace(value.Latitude, value.Longitude);
	}

	private void NotifyBusyState()
	{
		OnPropertyChanged(nameof(CanSearch));
		OnPropertyChanged(nameof(CanDownload));
		OnPropertyChanged(nameof(CanBrowse));
		OnPropertyChanged(nameof(CanEditInputs));
		OnPropertyChanged(nameof(CanClose));
		OnPropertyChanged(nameof(CanCancel));
	}

	[RelayCommand]
	private async Task SearchAsync()
	{
		if (!CanSearch)
			return;
		string query = PlaceQuery.Trim();
		if (query.Length == 0)
		{
			ErrorMessage = "Enter a place or address to search for.";
			return;
		}

		_searchCts?.Cancel();
		_searchCts?.Dispose();
		var cts = new CancellationTokenSource();
		_searchCts = cts;
		ErrorMessage = string.Empty;
		StatusMessage = "Searching for places...";
		IsSearching = true;
		SelectedPlace = null;
		SearchResults.Clear();
		try
		{
			IReadOnlyList<PlaceSearchResult> results = await _service.SearchPlacesAsync(query, cts.Token);
			if (!ReferenceEquals(_searchCts, cts))
				return;
			if (results.Count == 0)
			{
				ErrorMessage = "No places matched that search. Try a nearby town, a full address, or enter coordinates directly.";
				StatusMessage = string.Empty;
				return;
			}
			foreach (PlaceSearchResult place in results)
				SearchResults.Add(place);
			SelectedPlace = SearchResults[0];
			StatusMessage = string.Create(CultureInfo.InvariantCulture,
				$"Found {SearchResults.Count} place(s). Adjust the radius or coordinates if needed.");
		}
		catch (OperationCanceledException)
		{
			// The dialog closed or a new search replaced this one.
		}
		catch (DataAcquisitionException ex)
		{
			ErrorMessage = ex.Message;
			StatusMessage = string.Empty;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			ErrorMessage = $"Could not search for places: {ex.Message}";
			StatusMessage = string.Empty;
		}
		finally
		{
			if (ReferenceEquals(_searchCts, cts))
			{
				_searchCts = null;
				IsSearching = false;
			}
			cts.Dispose();
		}
	}

	[RelayCommand]
	private void ApplyRadius()
	{
		PlaceSearchResult? place = SelectedPlace;
		if (place is null)
		{
			ErrorMessage = "Search for and select a place first, then enter a radius.";
			return;
		}
		ErrorMessage = string.Empty;
		ApplyPlace(place.Latitude, place.Longitude);
	}

	private void ApplyPlace(double latitude, double longitude)
	{
		if (!TryParseRadius(out double radiusKm))
		{
			ErrorMessage = "Enter a radius in kilometres greater than 0, for example 1.5.";
			return;
		}

		_applyingPlace = true;
		try
		{
			GeoSelection selection = GeoSelection.Around(latitude, longitude, radiusKm);
			MinLatText = FormatCoordinate(selection.MinLat);
			MaxLatText = FormatCoordinate(selection.MaxLat);
			MinLonText = FormatCoordinate(selection.MinLon);
			MaxLonText = FormatCoordinate(selection.MaxLon);
		}
		finally
		{
			_applyingPlace = false;
		}
		UpdateBoundsSummary();
	}

	private bool TryParseRadius(out double radiusKm)
		=> double.TryParse(RadiusKmText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out radiusKm)
			&& double.IsFinite(radiusKm) && radiusKm > 0;

	private static string FormatCoordinate(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

	private bool TryReadBounds(out GeoSelection bounds, out string error)
	{
		bounds = default;
		if (!TryParseCoordinate(MinLatText, out double minLat)
			|| !TryParseCoordinate(MaxLatText, out double maxLat)
			|| !TryParseCoordinate(MinLonText, out double minLon)
			|| !TryParseCoordinate(MaxLonText, out double maxLon))
		{
			error = "Enter a number for the south, north, west, and east coordinates, or search for a place.";
			return false;
		}

		var candidate = new GeoSelection(minLat, maxLat, minLon, maxLon);
		if (!candidate.TryValidate(out error))
			return false;
		bounds = candidate;
		return true;
	}

	private static bool TryParseCoordinate(string text, out double value)
		=> double.TryParse((text ?? string.Empty).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

	private void UpdateBoundsSummary()
	{
		if (!TryReadBounds(out GeoSelection bounds, out string error))
		{
			BoundsSummary = error;
			return;
		}
		(double widthKm, double heightKm, double areaKm2) = bounds.ApproximateSize();
		BoundsSummary = string.Create(CultureInfo.InvariantCulture,
			$"Selected area: {widthKm:0.##} km × {heightKm:0.##} km, about {areaKm2:0.##} km².");
	}

	[RelayCommand]
	private async Task BrowseDirectoryAsync()
	{
		if (!CanBrowse)
			return;
		try
		{
			string? directory = await _dialogs.PickDirectoryAsync(OutputDirectory);
			if (!string.IsNullOrWhiteSpace(directory))
				OutputDirectory = directory;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			ErrorMessage = $"Could not open the folder picker: {ex.Message}";
		}
	}

	[RelayCommand]
	private async Task DownloadAsync()
	{
		if (!CanDownload)
			return;
		ErrorMessage = string.Empty;
		if (!TryReadBounds(out GeoSelection bounds, out string boundsError))
		{
			ErrorMessage = boundsError;
			return;
		}
		if (!DownloadOsm && !DownloadOverture)
		{
			ErrorMessage = "Select at least one data source: OpenStreetMap or Overture buildings.";
			return;
		}
		if (string.IsNullOrWhiteSpace(OutputDirectory))
		{
			ErrorMessage = "Choose an output folder for the downloaded data.";
			return;
		}
		if (string.IsNullOrWhiteSpace(FileName))
		{
			ErrorMessage = "Enter a file name for the downloaded data.";
			return;
		}

		var request = new DataDownloadRequest(OutputDirectory.Trim(), FileName.Trim(), bounds, DownloadOsm, DownloadOverture);
		var cts = new CancellationTokenSource();
		_downloadCts = cts;
		StatusMessage = "Starting download...";
		ProgressValue = 0;
		IsProgressIndeterminate = true;
		IsDownloading = true;
		var progress = new Progress<DataDownloadProgress>(report =>
		{
			if (!ReferenceEquals(_downloadCts, cts))
				return;
			StatusMessage = report.Message;
			if (report.Fraction is double fraction && double.IsFinite(fraction))
			{
				IsProgressIndeterminate = false;
				ProgressValue = Math.Clamp(fraction * 100.0, 0.0, 100.0);
			}
			else
			{
				IsProgressIndeterminate = true;
			}
		});

		try
		{
			DataDownloadResult result = await _service.DownloadAsync(request, progress, cts.Token);
			if (!ReferenceEquals(_downloadCts, cts))
				return;
			Result = result;
			ProgressValue = 100;
			StatusMessage = "Download complete.";
			RequestClose?.Invoke();
		}
		catch (OperationCanceledException) when (cts.IsCancellationRequested)
		{
			ErrorMessage = "Download cancelled. No files were changed.";
			StatusMessage = string.Empty;
		}
		catch (DataAcquisitionException ex)
		{
			ErrorMessage = ex.Message;
			StatusMessage = string.Empty;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			ErrorMessage = $"Download failed: {ex.Message}";
			StatusMessage = string.Empty;
		}
		finally
		{
			if (ReferenceEquals(_downloadCts, cts))
			{
				_downloadCts = null;
				IsDownloading = false;
				IsProgressIndeterminate = false;
			}
			cts.Dispose();
		}
	}

	[RelayCommand]
	private void CancelDownload()
	{
		_downloadCts?.Cancel();
	}

	[RelayCommand]
	private void Close()
	{
		if (IsDownloading)
			return;
		CancelAll();
		RequestClose?.Invoke();
	}

	/// <summary>Cancels any search or download in progress; called when the dialog closes.</summary>
	public void CancelAll()
	{
		_searchCts?.Cancel();
		_downloadCts?.Cancel();
	}
}
