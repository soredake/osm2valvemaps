using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

using Osm2ValveMaps.Core;
using Osm2ValveMaps.Core.Acquisition;

namespace Osm2ValveMaps.Tests;

public class DataAcquisitionTests
{
	private const int Zoom = 14;

	[Fact]
	public async Task DownloadAsync_WritesOsmAndOvertureAndReturnsEnrichableBuildings()
	{
		uint tileX = DataAcquisitionService.LongitudeLatitudeToTile(19.04, 47.50, Zoom).X;
		uint tileY = DataAcquisitionService.LongitudeLatitudeToTile(19.04, 47.50, Zoom).Y;
		const uint extent = 4096;
		int[] square = [1000, 1000, 1400, 1000, 1400, 1400, 1000, 1400];
		byte[] mvt = EncodeTile("building",
			[BuildingFeature("b1", square, extent, height: 12.5, floors: 4, subtype: "apartments")]);
		byte[] archive = BuildArchive(tileX, tileY, Zoom, mvt, viaLeaf: true);

		string releaseXml = """
			<ListBucketResult xmlns="http://s3.amazonaws.com/doc/2006-03-01/">
			  <CommonPrefixes><Prefix>release/2025-01-01.0/</Prefix></CommonPrefixes>
			  <CommonPrefixes><Prefix>release/2026-12-16.0/</Prefix></CommonPrefixes>
			  <CommonPrefixes><Prefix>release/2026-12-16.1/</Prefix></CommonPrefixes>
			</ListBucketResult>
			""";
		const string osm = """
			<?xml version="1.0" encoding="UTF-8"?>
			<osm version="0.6" generator="test">
			  <node id="1" lat="47.5" lon="19.04"/>
			  <node id="2" lat="47.5001" lon="19.0401"/>
			  <way id="10"><nd ref="1"/><nd ref="2"/><tag k="building" v="yes"/></way>
			</osm>
			""";
		var handler = new FakeAcquisitionHandler(releaseXml, archive, osm);
		using var client = new HttpClient(handler);
		var options = new DataAcquisitionOptions
		{
			NominatimBaseUri = new Uri("https://test.local/nominatim/"),
			OverpassUri = new Uri("https://test.local/overpass"),
			OvertureReleaseListUri = new Uri("https://test.local/?list-type=2&prefix=release/&delimiter=/"),
			OvertureTilesBaseUri = new Uri("https://test.local/overture/"),
			RetryAttempts = 1,
			RetryDelay = TimeSpan.Zero,
		};
		var service = new DataAcquisitionService(client, options);
		string directory = Path.Combine(Path.GetTempPath(), "osm2valvemaps-acq-test-" + Guid.NewGuid().ToString("N"));
		try
		{
			double lon = MvtDecoder.TileXToLongitude(Zoom, tileX, 1200.0 / extent);
			double lat = MvtDecoder.TileYToLatitude(Zoom, tileY, 1200.0 / extent);
			var bounds = new GeoSelection(lat - 0.0003, lat + 0.0003, lon - 0.0003, lon + 0.0003);
			var progress = new List<DataDownloadProgress>();

			DataDownloadResult result = await service.DownloadAsync(
				new DataDownloadRequest(directory, "custom name", bounds, DownloadOsm: true, DownloadOverture: true),
				new Progress<DataDownloadProgress>(progress.Add));

			Assert.NotNull(result.OsmPath);
			Assert.NotNull(result.OverturePath);
			Assert.Equal(Path.Combine(directory, "custom name.osm"), result.OsmPath);
			Assert.Equal(Path.Combine(directory, "custom name.overture.geojson"), result.OverturePath);
			Assert.True(File.Exists(result.OsmPath));
			Assert.True(File.Exists(result.OverturePath));
			Assert.Equal(1, result.OvertureBuildingCount);
			Assert.Contains("<osm version=\"0.6\"", await File.ReadAllTextAsync(result.OsmPath!));
			Assert.Contains("data=%5Bout%3Axml%5D", handler.OverpassBodies.Single());
			string overpassQuery = Uri.UnescapeDataString(handler.OverpassBodies.Single().Replace('+', ' '));
			Assert.Contains("way(r.wanted)(", overpassQuery);
			Assert.Contains("node(w.members)(", overpassQuery);
			Assert.DoesNotContain(">;", overpassQuery);
			Assert.NotEmpty(progress);

			List<OvertureBuildingRecord> records = OvertureBuildingEnricher.ParseOvertureGeoJson(await File.ReadAllTextAsync(result.OverturePath!));
			OvertureBuildingRecord record = Assert.Single(records);
			Assert.Equal("b1", record.Id);
			Assert.Equal(12.5, record.HeightMeters);
			Assert.Equal(4, record.NumFloors);
			Assert.Equal("apartments", record.Subtype);
			Assert.NotNull(record.Coordinates);
			Assert.All(record.Coordinates!, coordinate =>
			{
				Assert.InRange(coordinate.Lon, bounds.MinLon - 1e-7, bounds.MaxLon + 1e-7);
				Assert.InRange(coordinate.Lat, bounds.MinLat - 1e-7, bounds.MaxLat + 1e-7);
			});
			Assert.Equal(bounds.MinLon, record.Coordinates!.Min(c => c.Lon), 6);
			Assert.Equal(bounds.MaxLon, record.Coordinates.Max(c => c.Lon), 6);
			Assert.Equal(bounds.MinLat, record.Coordinates.Min(c => c.Lat), 6);
			Assert.Equal(bounds.MaxLat, record.Coordinates.Max(c => c.Lat), 6);
			Assert.Contains("2026-12-16.1/buildings.pmtiles", handler.PmtilesPaths.Distinct().Single());
			Assert.True(handler.PmtilesRequestCount > 1, "PMTiles fetch should use header, directory and tile range requests.");
		}
		finally
		{
			if (Directory.Exists(directory))
				Directory.Delete(directory, recursive: true);
		}
	}

	[Fact]
	public async Task DownloadAsync_CleansClippedOsmBeforeWritingIt()
	{
		string rawOsm = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Assets", "odessa-map.osm"));
		var handler = new FakeAcquisitionHandler("", [], rawOsm);
		using var client = new HttpClient(handler);
		var options = new DataAcquisitionOptions
		{
			OverpassUri = new Uri("https://test.local/overpass"),
			RetryAttempts = 1,
			RetryDelay = TimeSpan.Zero,
		};
		var service = new DataAcquisitionService(client, options);
		var bounds = new GeoSelection(46.4840534, 46.4858267, 30.7331685, 30.7357695);
		string directory = Path.Combine(Path.GetTempPath(), "osm2valvemaps-acq-test-" + Guid.NewGuid().ToString("N"));
		try
		{
			DataDownloadResult result = await service.DownloadAsync(
				new DataDownloadRequest(directory, "odessa", bounds, DownloadOsm: true, DownloadOverture: false));

			string xml = await File.ReadAllTextAsync(result.OsmPath!);
			OsmMap map = OsmReader.LoadXml(xml);
			Assert.Empty(map.Warnings);
			Assert.False(map.BoundsDerivedFromNodes);
			Assert.Equal(bounds.MinLat, map.Bounds.MinLat);
			Assert.Equal(bounds.MaxLat, map.Bounds.MaxLat);
			Assert.Equal(bounds.MinLon, map.Bounds.MinLon);
			Assert.Equal(bounds.MaxLon, map.Bounds.MaxLon);
			Assert.Equal(17, map.Buildings.Count);
			Assert.DoesNotContain("""<way id="160122346">""", xml);
			Assert.DoesNotContain("""<relation id="2181453">""", xml);
			string query = Uri.UnescapeDataString(handler.OverpassBodies.Single().Replace('+', ' '));
			Assert.Contains("way(r.wanted)(", query);
			Assert.Contains("node(w.wanted)(", query);
			Assert.Contains("node(w.members)(", query);
			Assert.DoesNotContain(">;", query);
		}
		finally
		{
			if (Directory.Exists(directory))
				Directory.Delete(directory, recursive: true);
		}
	}

	[Fact]
	public void DecodeBuildings_ClipsFootprintsToSelectionBoundsAndDropsOutsideOnes()
	{
		uint tileX = DataAcquisitionService.LongitudeLatitudeToTile(19.04, 47.50, Zoom).X;
		uint tileY = DataAcquisitionService.LongitudeLatitudeToTile(19.04, 47.50, Zoom).Y;
		const uint extent = 4096;
		byte[] mvt = EncodeTile("building",
		[
			BuildingFeature("inside", [1000, 1000, 3000, 1000, 3000, 3000, 1000, 3000], extent, height: 9),
			BuildingFeature("outside", [3300, 3300, 3900, 3300, 3900, 3900, 3300, 3900], extent),
		]);
		double centerLon = MvtDecoder.TileXToLongitude(Zoom, tileX, 2048.0 / extent);
		double centerLat = MvtDecoder.TileYToLatitude(Zoom, tileY, 2048.0 / extent);
		var bounds = new GeoSelection(centerLat - 0.0004, centerLat + 0.0004, centerLon - 0.0005, centerLon + 0.0005);

		MvtBuilding clipped = Assert.Single(MvtDecoder.DecodeBuildings(mvt, Zoom, tileX, tileY, bounds));

		Assert.Equal("inside", clipped.Id);
		Assert.Equal(9, clipped.Height);
		Assert.All(clipped.Ring, point =>
		{
			Assert.InRange(point.Lon, bounds.MinLon - 1e-12, bounds.MaxLon + 1e-12);
			Assert.InRange(point.Lat, bounds.MinLat - 1e-12, bounds.MaxLat + 1e-12);
		});
		Assert.Equal(bounds.MinLon, clipped.Ring.Min(p => p.Lon), 9);
		Assert.Equal(bounds.MaxLon, clipped.Ring.Max(p => p.Lon), 9);
		Assert.Equal(bounds.MinLat, clipped.Ring.Min(p => p.Lat), 9);
		Assert.Equal(bounds.MaxLat, clipped.Ring.Max(p => p.Lat), 9);
	}

	[Fact]
	public async Task DownloadAsync_RejectsExistingDestinationSymlinkBeforeWriting()
	{
		string directory = Path.Combine(Path.GetTempPath(), "osm2valvemaps-acq-test-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(directory);
		string outside = Path.Combine(Path.GetTempPath(), "osm2valvemaps-acq-outside-" + Guid.NewGuid().ToString("N") + ".txt");
		try
		{
			await File.WriteAllTextAsync(outside, "keep");
			File.CreateSymbolicLink(Path.Combine(directory, "map.osm"), outside);
			var service = new DataAcquisitionService(new HttpClient(new FakeAcquisitionHandler("<x/>", [], "")), new DataAcquisitionOptions { RetryAttempts = 1 });
			var bounds = new GeoSelection(47.49, 47.50, 19.03, 19.04);

			DataAcquisitionException error = await Assert.ThrowsAsync<DataAcquisitionException>(() =>
				service.DownloadAsync(new DataDownloadRequest(directory, "map", bounds, DownloadOsm: true, DownloadOverture: false)));

			Assert.Contains("symbolic link", error.Message, StringComparison.OrdinalIgnoreCase);
			Assert.Equal("keep", await File.ReadAllTextAsync(outside));
		}
		finally
		{
			if (Directory.Exists(directory))
				Directory.Delete(directory, recursive: true);
			if (File.Exists(outside))
				File.Delete(outside);
		}
	}

	[Theory]
	[InlineData(0, 45), InlineData(45, 0)]
	[InlineData(46, 45), InlineData(45, 46)]
	[InlineData(45.5, 45.5)]
	public void GeoSelection_RejectsInvertedOrEmptyBounds(double minLat,
		double minLon)
	{
		var bounds = new GeoSelection(minLat, 45, minLon, 45);
		Assert.False(bounds.TryValidate(out string error));
		Assert.NotEmpty(error);
	}

	[Fact]
	public void GeoSelection_AroundClampsToMercatorLimits()
	{
		GeoSelection north = GeoSelection.Around(85.05, 179.99, 50);
		Assert.Equal(GeoSelection.MercatorLatitudeLimit, north.MaxLat);
		Assert.Equal(180, north.MaxLon);
		Assert.True(north.TryValidate(out _));
	}

	[Fact]
	public void ComputeTileRange_ClampsAcrossAntimeridianEdges()
	{
		DataAcquisitionService.ComputeTileRange(new GeoSelection(-85, 85, -180, 180), Zoom, out uint minX, out uint maxX, out uint minY, out uint maxY);
		Assert.Equal(0u, minX);
		Assert.Equal((1u << Zoom) - 1, maxX);
		Assert.Equal(26u, minY);
		Assert.Equal(16357u, maxY);
	}

	private sealed record RawFeature(int Id, int[] Ring, (string Key, byte[] Value)[] Attributes);

	private static byte[] EncodeTile(string layerName, params RawFeature[] features)
	{
		var keys = new List<string>();
		var values = new List<byte[]>();
		var layer = new MemoryStream();
		WriteString(layer, 1, layerName);

		foreach (RawFeature raw in features)
		{
			var tags = new List<uint>();
			foreach ((string key, byte[] value) in raw.Attributes)
			{
				int keyIndex = keys.IndexOf(key);
				if (keyIndex < 0)
				{
					keys.Add(key);
					keyIndex = keys.Count - 1;
				}
				int valueIndex = values.FindIndex(v => v.AsSpan().SequenceEqual(value));
				if (valueIndex < 0)
				{
					values.Add(value);
					valueIndex = values.Count - 1;
				}
				tags.Add((uint)keyIndex);
				tags.Add((uint)valueIndex);
			}

			var geometry = new MemoryStream();
			WriteVarint(geometry, 9); // MoveTo, count 1
			WriteVarint(geometry, ZigZag(raw.Ring[0]));
			WriteVarint(geometry, ZigZag(raw.Ring[1]));
			WriteVarint(geometry, (uint)(2 | ((raw.Ring.Length / 2 - 1) << 3)));
			for (int i = 2; i < raw.Ring.Length; i += 2)
			{
				WriteVarint(geometry, ZigZag(raw.Ring[i] - raw.Ring[i - 2]));
				WriteVarint(geometry, ZigZag(raw.Ring[i + 1] - raw.Ring[i - 1]));
			}
			WriteVarint(geometry, 15); // ClosePath

			var packedTags = new MemoryStream();
			foreach (uint tag in tags)
				WriteVarint(packedTags, tag);

			var feature = new MemoryStream();
			WriteVarint(feature, 1, (ulong)raw.Id);
			WriteBytes(feature, 2, packedTags.ToArray());
			WriteVarint(feature, 3, 3); // polygon
			WriteBytes(feature, 4, geometry.ToArray());
			WriteBytes(layer, 2, feature.ToArray());
		}

		foreach (string key in keys)
			WriteString(layer, 3, key);
		foreach (byte[] value in values)
			WriteBytes(layer, 4, value);
		WriteVarint(layer, 5, 4096);
		WriteVarint(layer, 15, 2);

		var tile = new MemoryStream();
		WriteBytes(tile, 3, layer.ToArray());
		return tile.ToArray();
	}

	private static RawFeature BuildingFeature(string id, int[] ring, uint extent, double? height = null, int? floors = null, string? subtype = null)
	{
		var attributes = new List<(string, byte[])>();
		void AddString(string key, string value)
		{
			var v = new MemoryStream();
			WriteString(v, 1, value);
			attributes.Add((key, v.ToArray()));
		}
		AddString("id", id);
		if (height is not null)
		{
			var v = new MemoryStream();
			WriteFixed64(v, 3, BitConverter.DoubleToInt64Bits(height.Value));
			attributes.Add(("height", v.ToArray()));
		}
		if (floors is not null)
		{
			var v = new MemoryStream();
			WriteVarint(v, 4, (ulong)floors.Value);
			attributes.Add(("num_floors", v.ToArray()));
		}
		if (subtype is not null)
			AddString("subtype", subtype);
		return new RawFeature(1, ring, attributes.ToArray());
	}

	private static uint ZigZag(int value) => (uint)((value << 1) ^ (value >> 31));

	private static byte[] BuildArchive(uint x, uint y, int zoom, byte[] mvt, bool viaLeaf)
	{
		byte[] gzip;
		using (var compressed = new MemoryStream())
		{
			using (var gz = new GZipStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
				gz.Write(mvt);
			gzip = compressed.ToArray();
		}

		ulong tileId = PmTilesDirectory.TileId(zoom, x, y);
		byte[] tileDir = EncodeDirectory([(tileId, 1u, (uint)gzip.Length, 0ul)]);
		byte[] root;
		byte[] leaf = [];
		ulong leafOffset = 0, leafLength = 0;
		if (viaLeaf)
		{
			root = EncodeDirectory([(tileId, 0u, (uint)tileDir.Length, 0ul)]);
			leaf = tileDir;
			leafOffset = 127 + (ulong)root.Length;
			leafLength = (ulong)leaf.Length;
		}
		else
		{
			root = tileDir;
		}

		ulong tileDataOffset = 127 + (ulong)root.Length + (ulong)leaf.Length;
		var header = new byte[127];
		Encoding.ASCII.GetBytes("PMTiles").CopyTo(header, 0);
		header[7] = 3;
		WriteUInt64(header, 8, 127);
		WriteUInt64(header, 16, (ulong)root.Length);
		WriteUInt64(header, 40, leafOffset);
		WriteUInt64(header, 48, leafLength);
		WriteUInt64(header, 56, tileDataOffset);
		WriteUInt64(header, 64, (ulong)gzip.Length);
		WriteUInt64(header, 72, 1);
		WriteUInt64(header, 80, 1);
		WriteUInt64(header, 88, 1);
		header[97] = 1; // no internal compression
		header[98] = 2; // gzip tiles
		header[99] = 1; // MVT
		header[100] = (byte)zoom;
		header[101] = (byte)zoom;
		return [.. header, .. root, .. leaf, .. gzip];
	}

	private static byte[] EncodeDirectory((ulong TileId, uint RunLength, uint Length, ulong Offset)[] entries)
	{
		var s = new MemoryStream();
		WriteVarint(s, (ulong)entries.Length);
		ulong last = 0;
		foreach (var e in entries)
		{
			WriteVarint(s, e.TileId - last);
			last = e.TileId;
		}
		foreach (var e in entries)
			WriteVarint(s, e.RunLength);
		foreach (var e in entries)
			WriteVarint(s, e.Length);
		foreach (var e in entries)
			WriteVarint(s, e.Offset + 1);
		return s.ToArray();
	}

	private static void WriteUInt64(byte[] target, int offset, ulong value) =>
		System.Buffers.Binary.BinaryPrimitives.WriteUInt64LittleEndian(target.AsSpan(offset), value);

	private static void WriteVarint(Stream s, int field, ulong value)
	{
		WriteVarint(s, (ulong)((field << 3) | 0));
		WriteVarint(s, value);
	}

	private static void WriteFixed64(Stream s, int field, long value)
	{
		WriteVarint(s, (ulong)((field << 3) | 1));
		Span<byte> bytes = stackalloc byte[8];
		System.Buffers.Binary.BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
		s.Write(bytes);
	}

	private static void WriteString(Stream s, int field, string value) =>
		WriteBytes(s, field, Encoding.UTF8.GetBytes(value));

	private static void WriteBytes(Stream s, int field, byte[] bytes)
	{
		WriteVarint(s, (ulong)((field << 3) | 2));
		WriteVarint(s, (ulong)bytes.Length);
		s.Write(bytes);
	}

	private static void WriteVarint(Stream s, ulong value)
	{
		while (value >= 0x80)
		{
			s.WriteByte((byte)(value | 0x80));
			value >>= 7;
		}
		s.WriteByte((byte)value);
	}

	private sealed class FakeAcquisitionHandler(string releaseXml, byte[] archive, string osm) : HttpMessageHandler
	{
		public List<string> OverpassBodies { get; } = [];
		public List<string> PmtilesPaths { get; } = [];
		public int PmtilesRequestCount { get; private set; }

		protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
		{
			Uri uri = request.RequestUri!;
			if (uri.AbsolutePath.EndsWith(".pmtiles", StringComparison.OrdinalIgnoreCase))
			{
				PmtilesRequestCount++;
				PmtilesPaths.Add(uri.AbsolutePath);
				string range = request.Headers.TryGetValues("Range", out var values) ? values.Single() : string.Empty;
				if (!range.StartsWith("bytes=", StringComparison.Ordinal))
					return new HttpResponseMessage(HttpStatusCode.BadRequest);
				string[] parts = range["bytes=".Length..].Split('-');
				int start = int.Parse(parts[0]);
				int end = parts[1].Length == 0 ? archive.Length - 1 : int.Parse(parts[1]);
				end = Math.Min(end, archive.Length - 1);
				if (start > end)
					return new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable);
				var content = new ByteArrayContent(archive[start..(end + 1)]);
				content.Headers.ContentRange = new ContentRangeHeaderValue(start, end, archive.Length);
				return new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = content };
			}

			if (uri.AbsolutePath.Contains("overpass", StringComparison.OrdinalIgnoreCase))
			{
				OverpassBodies.Add(await request.Content!.ReadAsStringAsync(ct));
				return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(osm, Encoding.UTF8, "application/xml") };
			}

			if (request.RequestUri!.Query.Contains("list-type=2", StringComparison.Ordinal))
				return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(releaseXml, Encoding.UTF8, "application/xml") };

			return new HttpResponseMessage(HttpStatusCode.NotFound);
		}
	}
}
