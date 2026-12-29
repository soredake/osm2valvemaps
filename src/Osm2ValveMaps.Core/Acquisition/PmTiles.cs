using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO.Compression;

namespace Osm2ValveMaps.Core.Acquisition;

/// <summary>Fetches an inclusive byte range from the archive; must return exactly <c>length</c> bytes.</summary>
internal delegate Task<byte[]> PmTilesRangeFetcher(ulong offset, int length, CancellationToken ct);

internal sealed record PmTilesHeader(
	ulong RootOffset,
	ulong RootLength,
	ulong LeafOffset,
	ulong LeafLength,
	ulong TileDataOffset,
	ulong TileDataLength,
	byte InternalCompression,
	byte TileCompression,
	byte TileType,
	byte MinZoom,
	byte MaxZoom)
{
	public const int Length = 127;
	private const int MaxDirectoryBytes = 16 * 1024 * 1024;
	private const int MaxTileBytes = 16 * 1024 * 1024;

	public static PmTilesHeader Parse(ReadOnlySpan<byte> buffer)
	{
		if (buffer.Length < Length)
			throw new DataAcquisitionException("The Overture tile archive header is incomplete.");
		if (!buffer[..7].SequenceEqual("PMTiles"u8))
			throw new DataAcquisitionException("The Overture tile archive is not a PMTiles file.");
		if (buffer[7] != 3)
			throw new DataAcquisitionException($"PMTiles version {buffer[7]} is not supported.");

		var header = new PmTilesHeader(
			RootOffset: BinaryPrimitives.ReadUInt64LittleEndian(buffer.Slice(8, 8)),
			RootLength: BinaryPrimitives.ReadUInt64LittleEndian(buffer.Slice(16, 8)),
			LeafOffset: BinaryPrimitives.ReadUInt64LittleEndian(buffer.Slice(40, 8)),
			LeafLength: BinaryPrimitives.ReadUInt64LittleEndian(buffer.Slice(48, 8)),
			TileDataOffset: BinaryPrimitives.ReadUInt64LittleEndian(buffer.Slice(56, 8)),
			TileDataLength: BinaryPrimitives.ReadUInt64LittleEndian(buffer.Slice(64, 8)),
			InternalCompression: buffer[97],
			TileCompression: buffer[98],
			TileType: buffer[99],
			MinZoom: buffer[100],
			MaxZoom: buffer[101]);

		if (header.RootLength == 0 || header.RootLength > MaxDirectoryBytes)
			throw new DataAcquisitionException("The Overture tile archive root directory is out of range.");
		if (header.TileType != 1)
			throw new DataAcquisitionException("The Overture tile archive does not contain vector tiles.");
		PmTilesCompression.EnsureSupported(header.InternalCompression, "directory");
		PmTilesCompression.EnsureSupported(header.TileCompression, "tile");
		return header;
	}
}

internal readonly record struct PmTilesEntry(ulong TileId, uint RunLength, uint Length, ulong Offset);

internal readonly record struct PmTilesLocation(ulong Offset, uint Length);

internal static class PmTilesCompression
{
	public const byte None = 1;
	public const byte Gzip = 2;
	public const byte Brotli = 3;

	public static void EnsureSupported(byte kind, string what)
	{
		if (kind is None or Gzip or Brotli)
			return;
		throw new DataAcquisitionException(kind == 4
			? $"The Overture archive uses Zstandard {what} compression, which this app cannot decode."
			: $"The Overture archive uses an unsupported {what} compression type ({kind}).");
	}

	/// <summary>Decompresses according to the PMTiles compression enum, bounding the output size.</summary>
	public static byte[] Decompress(byte kind, byte[] data, int maxOutput)
	{
		EnsureSupported(kind, "data");
		if (kind == None)
		{
			if (data.Length > maxOutput)
				throw new DataAcquisitionException("The Overture archive returned an unexpectedly large block.");
			return data;
		}

		try
		{
			using Stream source = kind == Gzip
				? new GZipStream(new MemoryStream(data, writable: false), CompressionMode.Decompress)
				: new BrotliStream(new MemoryStream(data, writable: false), CompressionMode.Decompress);
			using var output = new MemoryStream();
			byte[] buffer = new byte[81920];
			int read;
			while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
			{
				if (output.Length + read > maxOutput)
					throw new DataAcquisitionException("The Overture archive returned a decompressed block that is too large.");
				output.Write(buffer, 0, read);
			}
			return output.ToArray();
		}
		catch (InvalidDataException ex)
		{
			throw new DataAcquisitionException("The Overture archive contains a corrupt compressed block.", ex);
		}
	}
}

internal static class PmTilesDirectory
{
	private const int MaxEntries = 4_000_000;

	public static List<PmTilesEntry> Decode(byte[] bytes)
	{
		int pos = 0;
		if (!TryReadVarint(bytes, ref pos, out ulong countValue) || countValue > MaxEntries)
			throw new DataAcquisitionException("The Overture tile index is malformed.");
		int count = (int)countValue;
		var entries = new PmTilesEntry[count];

		ulong tileId = 0;
		for (int i = 0; i < count; i++)
		{
			if (!TryReadVarint(bytes, ref pos, out ulong delta) || tileId > ulong.MaxValue - delta)
				throw new DataAcquisitionException("The Overture tile index is malformed.");
			tileId += delta;
			entries[i] = new PmTilesEntry(tileId, 0, 0, 0);
		}

		for (int i = 0; i < count; i++)
		{
			if (!TryReadVarint(bytes, ref pos, out ulong runLength) || runLength > uint.MaxValue)
				throw new DataAcquisitionException("The Overture tile index is malformed.");
			entries[i] = entries[i] with { RunLength = (uint)runLength };
		}

		for (int i = 0; i < count; i++)
		{
			if (!TryReadVarint(bytes, ref pos, out ulong length) || length > uint.MaxValue)
				throw new DataAcquisitionException("The Overture tile index is malformed.");
			entries[i] = entries[i] with { Length = (uint)length };
		}

		for (int i = 0; i < count; i++)
		{
			if (!TryReadVarint(bytes, ref pos, out ulong rawOffset))
				throw new DataAcquisitionException("The Overture tile index is malformed.");
			ulong offset;
			if (rawOffset == 0)
			{
				if (i == 0)
					throw new DataAcquisitionException("The Overture tile index is malformed.");
				PmTilesEntry previous = entries[i - 1];
				if (previous.Offset > ulong.MaxValue - previous.Length)
					throw new DataAcquisitionException("The Overture tile index is malformed.");
				offset = previous.Offset + previous.Length;
			}
			else
			{
				offset = rawOffset - 1;
			}
			entries[i] = entries[i] with { Offset = offset };
		}

		return [.. entries];
	}

	public static bool TryFind(List<PmTilesEntry> entries, ulong tileId, out PmTilesEntry entry)
	{
		int low = 0;
		int high = entries.Count - 1;
		int found = -1;
		while (low <= high)
		{
			int mid = low + ((high - low) / 2);
			if (entries[mid].TileId <= tileId)
			{
				found = mid;
				low = mid + 1;
			}
			else
			{
				high = mid - 1;
			}
		}

		if (found < 0)
		{
			entry = default;
			return false;
		}

		entry = entries[found];
		if (entry.RunLength == 0)
			return true;
		return tileId - entry.TileId < entry.RunLength;
	}

	/// <summary>PMTiles tile ID: tiles in lower zooms plus the Hilbert-curve position at this zoom.</summary>
	public static ulong TileId(int zoom, uint x, uint y)
	{
		ulong n = 1UL << zoom;
		if (x >= n || y >= n)
			throw new ArgumentOutOfRangeException(nameof(x));
		ulong id = ((1UL << (2 * zoom)) - 1) / 3;
		ulong tx = x;
		ulong ty = y;
		for (ulong side = n >> 1; side > 0; side >>= 1)
		{
			ulong rx = (tx & side) != 0 ? 1UL : 0UL;
			ulong ry = (ty & side) != 0 ? 1UL : 0UL;
			id += side * side * ((3 * rx) ^ ry);
			if (ry == 0)
			{
				if (rx == 1)
				{
					tx = side - 1 - tx;
					ty = side - 1 - ty;
				}
				(tx, ty) = (ty, tx);
			}
		}
		return id;
	}

	private static bool TryReadVarint(byte[] buffer, ref int pos, out ulong value)
	{
		value = 0;
		int shift = 0;
		while (pos < buffer.Length && shift < 64)
		{
			byte b = buffer[pos++];
			value |= (ulong)(b & 0x7F) << shift;
			if ((b & 0x80) == 0)
				return true;
			shift += 7;
		}
		return false;
	}
}

/// <summary>Thread-safe reader for one remote PMTiles v3 vector-tile archive.</summary>
internal sealed class PmTilesReader
{
	private const int MaxDirectoryBytes = 16 * 1024 * 1024;
	private const int MaxTileBytes = 16 * 1024 * 1024;
	private const int MaxLeafDepth = 4;

	private readonly PmTilesRangeFetcher _fetchRange;
	private readonly ConcurrentDictionary<(ulong Offset, uint Length), Lazy<Task<List<PmTilesEntry>>>> _leafCache = new();

	public PmTilesReader(PmTilesHeader header, List<PmTilesEntry> root, PmTilesRangeFetcher fetchRange)
	{
		Header = header;
		Root = root;
		_fetchRange = fetchRange;
	}

	public PmTilesHeader Header { get; }
	public List<PmTilesEntry> Root { get; }

	public static async Task<PmTilesReader> OpenAsync(PmTilesRangeFetcher fetchRange, CancellationToken ct)
	{
		byte[] headerBytes = await fetchRange(0, PmTilesHeader.Length, ct);
		PmTilesHeader header = PmTilesHeader.Parse(headerBytes);
		byte[] rawRoot = await fetchRange(CheckedOffset(header.RootOffset, "root directory"), CheckedLength(header.RootLength, MaxDirectoryBytes, "root directory"), ct);
		byte[] rootBytes = PmTilesCompression.Decompress(header.InternalCompression, rawRoot, MaxDirectoryBytes);
		return new PmTilesReader(header, PmTilesDirectory.Decode(rootBytes), fetchRange);
	}

	public async Task<PmTilesLocation?> LocateAsync(ulong tileId, CancellationToken ct)
	{
		List<PmTilesEntry> entries = Root;
		for (int depth = 0; depth <= MaxLeafDepth; depth++)
		{
			if (!PmTilesDirectory.TryFind(entries, tileId, out PmTilesEntry entry))
				return null;
			if (entry.RunLength > 0)
			{
				ulong offset = CheckedOffset(AddChecked(Header.TileDataOffset, entry.Offset, "tile"), "tile data");
				if (entry.Length == 0)
					return new PmTilesLocation(offset, 0);
				_ = CheckedLength(entry.Length, MaxTileBytes, "tile");
				return new PmTilesLocation(offset, entry.Length);
			}

			if (entry.Length == 0)
				return null;
			int leafLength = CheckedLength(entry.Length, MaxDirectoryBytes, "leaf directory");
			var key = (entry.Offset, entry.Length);
			Lazy<Task<List<PmTilesEntry>>> lazy = _leafCache.GetOrAdd(key, _ => new Lazy<Task<List<PmTilesEntry>>>(async () =>
			{
				byte[] raw = await _fetchRange(CheckedOffset(AddChecked(Header.LeafOffset, entry.Offset, "leaf directory"), "leaf directory"), leafLength, ct);
				byte[] decoded = PmTilesCompression.Decompress(Header.InternalCompression, raw, MaxDirectoryBytes);
				return PmTilesDirectory.Decode(decoded);
			}, LazyThreadSafetyMode.ExecutionAndPublication));
			try
			{
				entries = await lazy.Value;
			}
			catch
			{
				_leafCache.TryRemove(key, out _);
				throw;
			}
		}
		throw new DataAcquisitionException("The Overture tile index is nested too deeply.");
	}

	public async Task<byte[]?> ReadTileAsync(PmTilesLocation location, CancellationToken ct)
	{
		if (location.Length == 0)
			return [];
		int length = CheckedLength(location.Length, MaxTileBytes, "tile");
		byte[] raw = await _fetchRange(CheckedOffset(location.Offset, "tile"), length, ct);
		return PmTilesCompression.Decompress(Header.TileCompression, raw, MaxTileBytes);
	}

	private static int CheckedLength(ulong value, int max, string what)
	{
		if (value > (ulong)max)
			throw new DataAcquisitionException($"The Overture archive {what} is larger than this app supports.");
		return (int)value;
	}

	private static ulong CheckedOffset(ulong value, string what)
	{
		if (value > long.MaxValue)
			throw new DataAcquisitionException($"The Overture archive {what} offset is out of range.");
		return value;
	}

	private static ulong AddChecked(ulong left, ulong right, string what)
	{
		if (left > ulong.MaxValue - right)
			throw new DataAcquisitionException($"The Overture archive {what} offset is out of range.");
		return left + right;
	}
}
