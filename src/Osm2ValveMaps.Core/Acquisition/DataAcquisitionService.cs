using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Osm2ValveMaps.Core.Acquisition;

/// <summary>
/// Downloads OpenStreetMap data through the public Overpass API and Overture building footprints
/// through the public Overture PMTiles archive, using only public HTTP endpoints.
/// </summary>
public sealed partial class DataAcquisitionService : IDataAcquisitionService
{
	private const string UserAgent = "Osm2ValveMaps/1.0 (desktop map converter)";
	private const int OvertureZoom = 14;
	private const int MaxDirectoryBytes = 16 * 1024 * 1024;

	private readonly HttpClient _httpClient;
	private readonly DataAcquisitionOptions _options;

	public DataAcquisitionService(HttpClient? httpClient = null, DataAcquisitionOptions? options = null)
	{
		_options = options ?? new DataAcquisitionOptions();
		_httpClient = httpClient ?? CreateDefaultClient();
	}

	private static HttpClient CreateDefaultClient() => new(new SocketsHttpHandler
	{
		AutomaticDecompression = DecompressionMethods.All,
		PooledConnectionLifetime = TimeSpan.FromMinutes(5)
	})
	{
		Timeout = Timeout.InfiniteTimeSpan
	};

	public async Task<IReadOnlyList<PlaceSearchResult>> SearchPlacesAsync(string query, CancellationToken ct = default)
	{
		string trimmed = query?.Trim() ?? string.Empty;
		if (trimmed.Length == 0)
			throw new DataAcquisitionException("Enter a place or address to search for.");
		if (trimmed.Length > 200)
			throw new DataAcquisitionException("The place search is limited to 200 characters.");

		Uri uri = new(_options.NominatimBaseUri,
			$"search?format=jsonv2&limit=5&addressdetails=0&q={Uri.EscapeDataString(trimmed)}");
		using HttpResponseMessage response = await SendWithRetryAsync(() =>
		{
			var request = new HttpRequestMessage(HttpMethod.Get, uri);
			request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
			request.Headers.AcceptLanguage.ParseAdd("en");
			return request;
		}, HttpCompletionOption.ResponseContentRead, _options.RequestTimeout, ct).ConfigureAwait(false);

		string json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
		try
		{
			using JsonDocument doc = JsonDocument.Parse(json);
			if (doc.RootElement.ValueKind != JsonValueKind.Array)
				throw new DataAcquisitionException("The place search service returned an unexpected response.");

			var results = new List<PlaceSearchResult>();
			foreach (JsonElement item in doc.RootElement.EnumerateArray())
			{
				if (results.Count >= 5)
					break;
				if (item.ValueKind != JsonValueKind.Object)
					continue;
				string? name = ReadString(item, "display_name") ?? ReadString(item, "name");
				if (string.IsNullOrWhiteSpace(name))
					continue;
				if (!TryReadDouble(item, "lat", out double lat) || !TryReadDouble(item, "lon", out double lon))
					continue;
				if (!double.IsFinite(lat) || !double.IsFinite(lon)
					|| Math.Abs(lat) > GeoSelection.MercatorLatitudeLimit || Math.Abs(lon) > 180)
					continue;
				results.Add(new PlaceSearchResult(name, lat, lon));
			}
			return results;
		}
		catch (JsonException ex)
		{
			throw new DataAcquisitionException("The place search service returned an unexpected response.", ex);
		}
	}

	public async Task<DataDownloadResult> DownloadAsync(
		DataDownloadRequest request,
		IProgress<DataDownloadProgress>? progress = null,
		CancellationToken ct = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		string? validationError = ValidateRequest(request);
		if (validationError is not null)
			throw new DataAcquisitionException(validationError);

		string name = request.Name.Trim();
		string directory;
		try
		{
			directory = Path.GetFullPath(request.Directory.Trim());
			Directory.CreateDirectory(directory);
		}
		catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException or IOException or UnauthorizedAccessException)
		{
			throw new DataAcquisitionException($"Could not use the output folder '{request.Directory}': {ex.Message}", ex);
		}

		string finalOsm = Path.Combine(directory, name + ".osm");
		string finalOverture = Path.Combine(directory, name + ".overture.geojson");
		if (request.DownloadOsm && ValidateDestination(finalOsm, "OpenStreetMap file") is string osmProblem)
			throw new DataAcquisitionException(osmProblem);
		if (request.DownloadOverture && ValidateDestination(finalOverture, "Overture file") is string overtureProblem)
			throw new DataAcquisitionException(overtureProblem);
		string suffix = "." + Guid.NewGuid().ToString("N") + ".tmp";
		string tempOsm = finalOsm + suffix;
		string tempOverture = finalOverture + suffix;
		bool wroteTemp = false;

		try
		{
			int overtureCount = 0;
			if (request.DownloadOsm)
			{
				progress?.Report(new DataDownloadProgress("Downloading OpenStreetMap data from Overpass..."));
				await DownloadOsmAsync(request.Bounds, tempOsm, ct).ConfigureAwait(false);
				wroteTemp = true;
				progress?.Report(new DataDownloadProgress("OpenStreetMap data downloaded.",
					request.DownloadOverture ? 0.1 : 0.9));
			}

			if (request.DownloadOverture)
			{
				double baseFraction = request.DownloadOsm ? 0.1 : 0.0;
				double span = request.DownloadOsm ? 0.8 : 0.9;
				progress?.Report(new DataDownloadProgress("Finding the latest Overture release...", baseFraction));
				overtureCount = await DownloadOvertureAsync(
					request.Bounds, tempOverture, progress, baseFraction, span, ct).ConfigureAwait(false);
				wroteTemp = true;
			}

			progress?.Report(new DataDownloadProgress("Saving downloaded files...", 0.95));
			ct.ThrowIfCancellationRequested();
			if (request.DownloadOsm)
				File.Move(tempOsm, finalOsm, overwrite: true);
			if (request.DownloadOverture)
				File.Move(tempOverture, finalOverture, overwrite: true);

			progress?.Report(new DataDownloadProgress("Download complete.", 1.0));
			return new DataDownloadResult(
				request.DownloadOsm ? finalOsm : null,
				request.DownloadOverture ? finalOverture : null,
				overtureCount);
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch (DataAcquisitionException)
		{
			throw;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			throw new DataAcquisitionException($"Could not save the downloaded data: {ex.Message}", ex);
		}
		finally
		{
			if (wroteTemp || File.Exists(tempOsm))
				TryDelete(tempOsm);
			if (wroteTemp || File.Exists(tempOverture))
				TryDelete(tempOverture);
		}
	}

	private static string? ValidateDestination(string path, string label)
	{
		if (Directory.Exists(path))
			return $"The destination {label} '{path}' is a folder. Choose a different file name or output folder.";
		if (File.Exists(path) && new FileInfo(path).LinkTarget is not null)
			return $"The destination {label} '{path}' is a symbolic link. Choose a different file name or output folder so the download does not replace another file.";
		return null;
	}

	private static string? ValidateRequest(DataDownloadRequest request)
	{
		if (string.IsNullOrWhiteSpace(request.Name))
			return "Enter a file name for the downloaded data.";
		string name = request.Name.Trim();
		if (name is "." or ".." || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
			|| name.Contains('/') || name.Contains('\\'))
			return "The file name cannot contain path separators or characters such as < > : \" | ? *.";
		if (!request.DownloadOsm && !request.DownloadOverture)
			return "Select at least one data source: OpenStreetMap or Overture buildings.";
		if (string.IsNullOrWhiteSpace(request.Directory))
			return "Choose an output folder for the downloaded data.";
		if (!request.Bounds.TryValidate(out string boundsError))
			return boundsError;
		return null;
	}

	private async Task DownloadOsmAsync(GeoSelection bounds, string path, CancellationToken ct)
	{
		string bbox = string.Create(CultureInfo.InvariantCulture,
			$"{bounds.MinLat:0.000000},{bounds.MinLon:0.000000},{bounds.MaxLat:0.000000},{bounds.MaxLon:0.000000}");
		// Select only relations that touch the box, clip their member ways to it, and keep only
		// the nodes inside the box, so country boundaries and coastlines cannot pull the whole
		// region into the extract. Ways crossing the edge then carry dangling node references
		// or open rings; OsmExtractCleaner removes that incomplete geometry before the file is
		// handed to the reader, instead of letting it surface as map warnings.
		string query = $"""
			[out:xml][timeout:120];
			(
			  node({bbox});
			  way({bbox});
			  relation({bbox});
			)->.wanted;
			way(r.wanted)({bbox})->.members;
			(
			  node(w.wanted)({bbox});
			  node(w.members)({bbox});
			)->.waynodes;
			(
			  .wanted;
			  .members;
			  .waynodes;
			);
			out body qt;
			""";

		using HttpResponseMessage response = await SendWithRetryAsync(() =>
		{
			var request = new HttpRequestMessage(HttpMethod.Post, _options.OverpassUri)
			{
				Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("data", query)])
			};
			request.Headers.Accept.ParseAdd("application/osm3s+xml");
			request.Headers.Accept.ParseAdd("application/xml");
			request.Headers.Accept.ParseAdd("*/*");
			return request;
		}, HttpCompletionOption.ResponseHeadersRead, TimeSpan.FromSeconds(120), ct).ConfigureAwait(false);

		using var downloadCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		downloadCts.CancelAfter(TimeSpan.FromMinutes(4));
		try
		{
			await using Stream source = await response.Content.ReadAsStreamAsync(downloadCts.Token).ConfigureAwait(false);
			await using var destination = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
			byte[] buffer = new byte[81920];
			long total = 0;
			int read;
			while ((read = await source.ReadAsync(buffer, downloadCts.Token).ConfigureAwait(false)) > 0)
			{
				total += read;
				if (total > _options.MaxOsmBytes)
					throw new DataAcquisitionException(
						$"OpenStreetMap data for this area is larger than {_options.MaxOsmBytes / (1024 * 1024)} MB. Choose a smaller area.");
				await destination.WriteAsync(buffer.AsMemory(0, read), downloadCts.Token).ConfigureAwait(false);
			}
			await destination.FlushAsync(downloadCts.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			throw new DataAcquisitionException("The OpenStreetMap download timed out. Choose a smaller area or try again later.");
		}
		catch (IOException ex)
		{
			throw new DataAcquisitionException($"The OpenStreetMap download was interrupted: {ex.Message}", ex);
		}

		string? problem = InspectOsmFile(path);
		if (problem is not null)
			throw new DataAcquisitionException(problem);
		try
		{
			OsmExtractCleaner.CleanInPlace(path, bounds);
		}
		catch (Exception ex) when (ex is XmlException or IOException)
		{
			throw new DataAcquisitionException($"The OpenStreetMap download could not be prepared for the map reader: {ex.Message}", ex);
		}
	}

	private static string? InspectOsmFile(string path)
	{
		try
		{
			using var stream = File.OpenRead(path);
			byte[] head = new byte[Math.Min(64 * 1024, stream.Length)];
			int read = stream.Read(head, 0, head.Length);
			if (read == 0)
				return "The OpenStreetMap service returned an empty response. Try again or choose a smaller area.";
			string text = Encoding.UTF8.GetString(head, 0, read);
			if (text.Contains("<html", StringComparison.OrdinalIgnoreCase)
				|| text.Contains("<!DOCTYPE html", StringComparison.OrdinalIgnoreCase))
				return "The OpenStreetMap service returned a web page instead of map data. Try again later or choose a smaller area.";
			if (text.Contains("<remark", StringComparison.OrdinalIgnoreCase))
				return "The OpenStreetMap service reported an error for this area: " + ExtractRemark(text);
			if (!text.Contains("<osm", StringComparison.OrdinalIgnoreCase))
				return "The OpenStreetMap service returned data that is not an OSM XML file.";
			if (!text.Contains("<node", StringComparison.OrdinalIgnoreCase)
				&& !text.Contains("<way", StringComparison.OrdinalIgnoreCase)
				&& !text.Contains("<relation", StringComparison.OrdinalIgnoreCase))
				return "The selected area has no OpenStreetMap data. Try a different area.";
			return null;
		}
		catch (IOException ex)
		{
			throw new DataAcquisitionException($"Could not check the downloaded OpenStreetMap file: {ex.Message}", ex);
		}
	}

	private static string ExtractRemark(string xml)
	{
		Match match = RemarkRegex().Match(xml);
		if (!match.Success)
			return "unknown error.";
		string remark = WebUtility.HtmlDecode(match.Groups[1].Value).Trim();
		return remark.Length > 240 ? remark[..240] + "..." : remark;
	}

	private async Task<string> FindLatestReleaseAsync(CancellationToken ct)
	{
		try
		{
			using HttpResponseMessage response = await SendWithRetryAsync(() =>
			{
				var request = new HttpRequestMessage(HttpMethod.Get, _options.OvertureReleaseListUri);
				request.Headers.Accept.ParseAdd("application/xml");
				return request;
			}, HttpCompletionOption.ResponseContentRead, _options.RequestTimeout, ct).ConfigureAwait(false);
			string xml = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
			var releases = new List<(string Date, int Build, string Name)>();
			using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings
			{
				DtdProcessing = DtdProcessing.Prohibit,
				XmlResolver = null,
				IgnoreWhitespace = true
			});
			while (reader.Read())
			{
				if (reader.NodeType != XmlNodeType.Element || reader.LocalName != "Prefix")
					continue;
				string prefix = reader.ReadElementContentAsString();
				Match match = ReleasePrefixRegex().Match(prefix);
				if (match.Success && int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int build))
					releases.Add((match.Groups[1].Value, build, match.Value));
			}

			if (releases.Count > 0)
			{
				var latest = releases.OrderByDescending(r => r.Date, StringComparer.Ordinal).ThenByDescending(r => r.Build).First();
				return $"{latest.Date}.{latest.Build}";
			}
		}
		catch (OperationCanceledException) when (ct.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex) when (ex is DataAcquisitionException or XmlException or IOException or InvalidOperationException)
		{
			// Fall through to the bundled fallback release.
		}

		return _options.FallbackRelease;
	}

	private async Task<int> DownloadOvertureAsync(
		GeoSelection bounds,
		string path,
		IProgress<DataDownloadProgress>? progress,
		double baseFraction,
		double span,
		CancellationToken ct)
	{
		string release = await FindLatestReleaseAsync(ct).ConfigureAwait(false);
		Uri archiveUri = Combine(_options.OvertureTilesBaseUri, $"tiles/{release}/buildings.pmtiles");

		ComputeTileRange(bounds, OvertureZoom, out uint minX, out uint maxX, out uint minY, out uint maxY);
		long tileCount = (long)(maxX - minX + 1) * (maxY - minY + 1);
		if (tileCount > _options.MaxOvertureTiles)
		{
			throw new DataAcquisitionException(
				$"This area is too large for Overture building data ({tileCount:N0} tiles; the limit is {_options.MaxOvertureTiles:N0}). Choose a smaller area.");
		}

		var tiles = new List<(uint X, uint Y)>((int)tileCount);
		for (uint x = minX; x <= maxX; x++)
		{
			for (uint y = minY; y <= maxY; y++)
				tiles.Add((x, y));
		}

		PmTilesReader reader;
		try
		{
			reader = await PmTilesReader.OpenAsync(
				(offset, length, token) => FetchRangeAsync(archiveUri, offset, length, token), ct).ConfigureAwait(false);
		}
		catch (DataAcquisitionException ex)
		{
			throw new DataAcquisitionException($"Could not open Overture release {release}: {ex.Message}", ex);
		}

		var buildings = new ConcurrentDictionary<string, MvtBuilding>(StringComparer.Ordinal);
		int added = 0;
		int completed = 0;
		progress?.Report(new DataDownloadProgress(
			$"Downloading Overture buildings ({tiles.Count:N0} tiles, release {release})...", baseFraction));

		try
		{
			await Parallel.ForEachAsync(tiles, new ParallelOptions
			{
				MaxDegreeOfParallelism = Math.Max(1, _options.TileConcurrency),
				CancellationToken = ct
			}, async (tile, token) =>
			{
				ulong tileId = PmTilesDirectory.TileId(OvertureZoom, tile.X, tile.Y);
				PmTilesLocation? location = await reader.LocateAsync(tileId, token).ConfigureAwait(false);
				if (location is { Length: > 0 })
				{
					byte[]? bytes = await reader.ReadTileAsync(location.Value, token).ConfigureAwait(false);
					if (bytes is { Length: > 0 })
					{
						foreach (MvtBuilding building in MvtDecoder.DecodeBuildings(bytes, OvertureZoom, tile.X, tile.Y, bounds))
						{
							if (buildings.TryAdd(building.Id, building)
								&& Interlocked.Increment(ref added) > _options.MaxOvertureBuildings)
							{
								throw new DataAcquisitionException(
									$"This area contains more than {_options.MaxOvertureBuildings:N0} Overture buildings. Choose a smaller area.");
							}
						}
					}
				}

				int done = Interlocked.Increment(ref completed);
				double fraction = baseFraction + span * (done / (double)tiles.Count);
				progress?.Report(new DataDownloadProgress(
					$"Downloading Overture buildings ({done:N0} of {tiles.Count:N0} tiles)...",
					Math.Clamp(fraction, 0.0, 1.0)));
			}).ConfigureAwait(false);
		}
		catch (AggregateException ex) when (ex.InnerExceptions.Count == 1)
		{
			ExceptionDispatchInfo.Capture(ex.InnerExceptions[0]).Throw();
		}

		progress?.Report(new DataDownloadProgress(
			$"Writing {buildings.Count:N0} Overture buildings to GeoJSON...", Math.Clamp(baseFraction + span, 0.0, 0.92)));
		await WriteOvertureGeoJsonAsync(buildings.Values, path, ct).ConfigureAwait(false);
		return buildings.Count;
	}

	private async Task WriteOvertureGeoJsonAsync(IEnumerable<MvtBuilding> buildings, string path, CancellationToken ct)
	{
		await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
		await using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false });
		writer.WriteStartObject();
		writer.WriteString("type", "FeatureCollection");
		writer.WriteStartArray("features");
		foreach (MvtBuilding building in buildings.OrderBy(b => b.Id, StringComparer.Ordinal))
		{
			ct.ThrowIfCancellationRequested();
			writer.WriteStartObject();
			writer.WriteString("type", "Feature");
			writer.WriteString("id", building.Id);
			writer.WriteStartObject("properties");
			if (building.Height is double height)
				writer.WriteNumber("height", height);
			if (building.MinHeight is double minHeight)
				writer.WriteNumber("min_height", minHeight);
			if (building.NumFloors is double floors)
				writer.WriteNumber("num_floors", floors);
			if (building.MinFloor is double minFloor)
				writer.WriteNumber("min_floor", minFloor);
			if (!string.IsNullOrWhiteSpace(building.Subtype))
				writer.WriteString("subtype", building.Subtype);
			writer.WriteEndObject();
			writer.WriteStartObject("geometry");
			writer.WriteString("type", "Polygon");
			writer.WriteStartArray("coordinates");
			writer.WriteStartArray();
			WriteRing(writer, building.Ring);
			writer.WriteEndArray();
			writer.WriteEndArray();
			writer.WriteEndObject();
			writer.WriteEndObject();
		}
		writer.WriteEndArray();
		writer.WriteEndObject();
		await writer.FlushAsync(ct).ConfigureAwait(false);
	}

	private static void WriteRing(Utf8JsonWriter writer, IReadOnlyList<(double Lon, double Lat)> ring)
	{
		double area = 0;
		for (int i = 0; i < ring.Count; i++)
		{
			(double lon1, double lat1) = ring[i];
			(double lon2, double lat2) = ring[(i + 1) % ring.Count];
			area += lon1 * lat2 - lon2 * lat1;
		}
		bool reverse = area < 0;
		for (int n = 0; n < ring.Count; n++)
		{
			int index = reverse ? ring.Count - 1 - n : n;
			WriteCoordinate(writer, ring[index].Lon, ring[index].Lat);
		}
		WriteCoordinate(writer, reverse ? ring[^1].Lon : ring[0].Lon, reverse ? ring[^1].Lat : ring[0].Lat);
	}

	private static void WriteCoordinate(Utf8JsonWriter writer, double lon, double lat)
	{
		writer.WriteStartArray();
		writer.WriteNumberValue(Math.Round(lon, 7));
		writer.WriteNumberValue(Math.Round(lat, 7));
		writer.WriteEndArray();
	}

	internal static void ComputeTileRange(GeoSelection bounds, int zoom, out uint minX, out uint maxX, out uint minY, out uint maxY)
	{
		(uint x1, uint y1) = LongitudeLatitudeToTile(bounds.MinLon, bounds.MaxLat, zoom);
		(uint x2, uint y2) = LongitudeLatitudeToTile(bounds.MaxLon, bounds.MinLat, zoom);
		minX = Math.Min(x1, x2);
		maxX = Math.Max(x1, x2);
		minY = Math.Min(y1, y2);
		maxY = Math.Max(y1, y2);
	}

	internal static (uint X, uint Y) LongitudeLatitudeToTile(double longitude, double latitude, int zoom)
	{
		double n = Math.Pow(2, zoom);
		double x = Math.Floor((longitude + 180.0) / 360.0 * n);
		double lat = Math.Clamp(latitude, -GeoSelection.MercatorLatitudeLimit, GeoSelection.MercatorLatitudeLimit) * Math.PI / 180.0;
		double y = Math.Floor((1.0 - Math.Log(Math.Tan(lat) + 1.0 / Math.Cos(lat)) / Math.PI) / 2.0 * n);
		uint last = (uint)((1 << zoom) - 1);
		uint tx = (uint)Math.Clamp(x, 0, last);
		uint ty = (uint)Math.Clamp(y, 0, last);
		return (tx, ty);
	}

	private async Task<byte[]> FetchRangeAsync(Uri archiveUri, ulong offset, int length, CancellationToken ct)
	{
		if (offset > long.MaxValue || length <= 0)
			throw new DataAcquisitionException("The Overture archive asked for an invalid byte range.");
		long end = (long)offset + length - 1;
		string range = $"bytes={offset}-{end}";
		using HttpResponseMessage response = await SendWithRetryAsync(() =>
		{
			var request = new HttpRequestMessage(HttpMethod.Get, archiveUri);
			request.Headers.TryAddWithoutValidation("Range", range);
			request.Headers.Accept.ParseAdd("*/*");
			return request;
		}, HttpCompletionOption.ResponseHeadersRead, _options.RequestTimeout, ct).ConfigureAwait(false);

		if (response.StatusCode != HttpStatusCode.PartialContent)
			throw new DataAcquisitionException("The Overture tile server did not honor byte-range requests.");

		using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
		readCts.CancelAfter(_options.RequestTimeout);
		try
		{
			await using Stream stream = await response.Content.ReadAsStreamAsync(readCts.Token).ConfigureAwait(false);
			byte[] buffer = new byte[length];
			int total = 0;
			while (total < length)
			{
				int read = await stream.ReadAsync(buffer.AsMemory(total, length - total), readCts.Token).ConfigureAwait(false);
				if (read == 0)
					throw new DataAcquisitionException("The Overture tile server returned a truncated byte range.");
				total += read;
			}
			return buffer;
		}
		catch (OperationCanceledException) when (!ct.IsCancellationRequested)
		{
			throw new DataAcquisitionException("The Overture tile server took too long to respond.");
		}
		catch (IOException ex)
		{
			throw new DataAcquisitionException($"Could not read from the Overture tile server: {ex.Message}", ex);
		}
	}

	private async Task<HttpResponseMessage> SendWithRetryAsync(
		Func<HttpRequestMessage> requestFactory,
		HttpCompletionOption completionOption,
		TimeSpan requestTimeout,
		CancellationToken ct)
	{
		int attempts = Math.Max(1, _options.RetryAttempts);
		for (int attempt = 1; ; attempt++)
		{
			HttpResponseMessage? response = null;
			using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
			timeoutCts.CancelAfter(requestTimeout);
			try
			{
				using var request = requestFactory();
				request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
				response = await _httpClient.SendAsync(request, completionOption, timeoutCts.Token).ConfigureAwait(false);
				if (response.IsSuccessStatusCode)
					return response;

				int status = (int)response.StatusCode;
				string detail = await ReadErrorDetailAsync(response, timeoutCts.Token).ConfigureAwait(false);
				response.Dispose();
				response = null;
				string message = status == 429
					? "The data service is rate limiting requests (HTTP 429). Wait a moment and try again."
					: status == 404
						? "The requested data was not found on the server (HTTP 404). Try again later."
						: $"The data service returned HTTP {status}.";
				if (!string.IsNullOrWhiteSpace(detail))
					message += " " + detail;

				if (!IsTransientStatus(status) || attempt >= attempts)
					throw new DataAcquisitionException(message);

				await DelayBeforeRetryAsync(attempt, ct).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (!ct.IsCancellationRequested)
			{
				response?.Dispose();
				if (attempt >= attempts)
					throw new DataAcquisitionException("The data service did not respond in time. Check your internet connection and try again.");
				await DelayBeforeRetryAsync(attempt, ct).ConfigureAwait(false);
			}
			catch (HttpRequestException ex)
			{
				response?.Dispose();
				if (attempt >= attempts)
					throw new DataAcquisitionException($"Could not reach the data service: {ex.Message}", ex);
				await DelayBeforeRetryAsync(attempt, ct).ConfigureAwait(false);
			}
		}
	}

	private async Task DelayBeforeRetryAsync(int attempt, CancellationToken ct)
	{
		if (_options.RetryDelay > TimeSpan.Zero)
			await Task.Delay(_options.RetryDelay * attempt, ct).ConfigureAwait(false);
	}

	private static bool IsTransientStatus(int status) => status is 408 or 429 or 500 or 502 or 503 or 504;

	private static async Task<string> ReadErrorDetailAsync(HttpResponseMessage response, CancellationToken ct)
	{
		try
		{
			await using Stream stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
			byte[] buffer = new byte[512];
			int total = 0;
			while (total < buffer.Length)
			{
				int read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct).ConfigureAwait(false);
				if (read == 0)
					break;
				total += read;
			}
			if (total == 0)
				return string.Empty;
			string text = Encoding.UTF8.GetString(buffer, 0, total);
			text = Regex.Replace(text, @"\s+", " ").Trim();
			if (text.StartsWith('<'))
				return string.Empty;
			return text.Length > 200 ? text[..200] + "..." : text;
		}
		catch (Exception ex) when (ex is IOException or HttpRequestException or OperationCanceledException)
		{
			return string.Empty;
		}
	}

	private static Uri Combine(Uri baseUri, string relative)
	{
		string text = baseUri.AbsoluteUri;
		if (!text.EndsWith('/'))
			text += "/";
		return new Uri(new Uri(text), relative);
	}

	private static string? ReadString(JsonElement element, string name)
		=> element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	private static bool TryReadDouble(JsonElement element, string name, out double value)
	{
		value = 0;
		if (!element.TryGetProperty(name, out JsonElement property))
			return false;
		if (property.ValueKind == JsonValueKind.Number)
			return property.TryGetDouble(out value);
		if (property.ValueKind == JsonValueKind.String)
			return double.TryParse(property.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
		return false;
	}

	private static void TryDelete(string path)
	{
		try
		{
			if (File.Exists(path))
				File.Delete(path);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			// Best-effort cleanup of a temporary file.
		}
	}

	[GeneratedRegex(@"<remark[^>]*>(.*?)</remark>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
	private static partial Regex RemarkRegex();

	[GeneratedRegex(@"^release/(\d{4}-\d{2}-\d{2})\.(\d+)/$")]
	private static partial Regex ReleasePrefixRegex();
}
