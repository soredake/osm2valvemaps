using System.Globalization;

namespace Osm2ValveMaps.Core.Acquisition;

/// <summary>A latitude/longitude rectangle selected for download.</summary>
public readonly record struct GeoSelection(double MinLat, double MaxLat, double MinLon, double MaxLon)
{
	/// <summary>Latitude limit of the Web Mercator projection used by OSM tiles and Overture tiles.</summary>
	public const double MercatorLatitudeLimit = 85.05112878;

	/// <summary>Validates the rectangle and returns a message suitable for showing to the user.</summary>
	public bool TryValidate(out string error)
	{
		if (!double.IsFinite(MinLat) || !double.IsFinite(MaxLat) || !double.IsFinite(MinLon) || !double.IsFinite(MaxLon))
		{
			error = "Enter a number for every latitude and longitude.";
			return false;
		}

		if (Math.Abs(MinLat) > MercatorLatitudeLimit || Math.Abs(MaxLat) > MercatorLatitudeLimit)
		{
			error = string.Create(CultureInfo.InvariantCulture,
				$"Latitude must be between -{MercatorLatitudeLimit:0.#####} and {MercatorLatitudeLimit:0.#####} degrees.");
			return false;
		}

		if (MinLon < -180 || MaxLon > 180)
		{
			error = "Longitude must be between -180 and 180 degrees.";
			return false;
		}

		if (MinLat >= MaxLat)
		{
			error = "North latitude must be greater than south latitude.";
			return false;
		}

		if (MinLon >= MaxLon)
		{
			error = "East longitude must be greater than west longitude. Selections that cross the antimeridian are not supported.";
			return false;
		}

		error = string.Empty;
		return true;
	}

	/// <summary>Approximate width and height of the selection in kilometres at its centre latitude.</summary>
	public (double WidthKm, double HeightKm, double AreaKm2) ApproximateSize()
	{
		const double kilometresPerDegree = 111.32;
		double midLatRadians = (MinLat + MaxLat) * 0.5 * Math.PI / 180.0;
		double width = (MaxLon - MinLon) * kilometresPerDegree * Math.Max(0.01, Math.Cos(midLatRadians));
		double height = (MaxLat - MinLat) * kilometresPerDegree;
		return (width, height, width * height);
	}

	/// <summary>Builds a square selection around a point for a radius in kilometres.</summary>
	public static GeoSelection Around(double latitude, double longitude, double radiusKm)
	{
		if (radiusKm <= 0 || !double.IsFinite(radiusKm))
			throw new ArgumentOutOfRangeException(nameof(radiusKm));

		const double kilometresPerDegree = 111.32;
		double latMargin = radiusKm / kilometresPerDegree;
		double cosLat = Math.Max(0.01, Math.Cos(latitude * Math.PI / 180.0));
		double lonMargin = radiusKm / (kilometresPerDegree * cosLat);
		double minLat = Math.Max(-MercatorLatitudeLimit, latitude - latMargin);
		double maxLat = Math.Min(MercatorLatitudeLimit, latitude + latMargin);
		double minLon = Math.Max(-180.0, longitude - lonMargin);
		double maxLon = Math.Min(180.0, longitude + lonMargin);
		return new GeoSelection(minLat, maxLat, minLon, maxLon);
	}
}

/// <summary>A place returned by the OpenStreetMap Nominatim search service.</summary>
public sealed record PlaceSearchResult(string DisplayName, double Latitude, double Longitude);

/// <summary>Everything needed to download OpenStreetMap and/or Overture data into a folder.</summary>
public sealed record DataDownloadRequest(
	string Directory,
	string Name,
	GeoSelection Bounds,
	bool DownloadOsm,
	bool DownloadOverture);

/// <summary>A progress report from a data download. Fraction is 0..1 when known.</summary>
public sealed record DataDownloadProgress(string Message, double? Fraction = null);

/// <summary>Paths written by a data download. Either path is null when that source was not requested.</summary>
public sealed record DataDownloadResult(string? OsmPath, string? OverturePath, int OvertureBuildingCount);

/// <summary>Settings that control the remote data endpoints. The defaults are the public services.</summary>
public sealed class DataAcquisitionOptions
{
	public Uri NominatimBaseUri { get; init; } = new("https://nominatim.openstreetmap.org/");
	public Uri OverpassUri { get; init; } = new("https://overpass-api.de/api/interpreter");
	public Uri OvertureReleaseListUri { get; init; } = new("https://overturemaps-us-west-2.s3.amazonaws.com/?list-type=2&prefix=release/&delimiter=/");
	public Uri OvertureTilesBaseUri { get; init; } = new("https://overturemaps-extras-us-west-2.s3.us-west-2.amazonaws.com/");
	public string FallbackRelease { get; init; } = "2026-12-16.0";
	public int RetryAttempts { get; init; } = 3;
	public TimeSpan RetryDelay { get; init; } = TimeSpan.FromMilliseconds(300);
	public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(60);
	public int MaxOvertureTiles { get; init; } = 4096;
	public int MaxOvertureBuildings { get; init; } = 300_000;
	public int MaxOsmBytes { get; init; } = 512 * 1024 * 1024;
	public int TileConcurrency { get; init; } = 4;
}

/// <summary>An expected failure while searching or downloading data; the message can be shown directly.</summary>
public sealed class DataAcquisitionException(string message, Exception? innerException = null)
	: Exception(message, innerException);

/// <summary>Searches for places and downloads OpenStreetMap and Overture data for a selected area.</summary>
public interface IDataAcquisitionService
{
	Task<IReadOnlyList<PlaceSearchResult>> SearchPlacesAsync(string query, CancellationToken ct = default);

	Task<DataDownloadResult> DownloadAsync(
		DataDownloadRequest request,
		IProgress<DataDownloadProgress>? progress = null,
		CancellationToken ct = default);
}
