using System.Buffers.Binary;
using System.IO.Compression;

namespace Osm2ValveMaps.Core;

/// <summary>
/// Reads PBF container framing: 4-byte big-endian header size, BlobHeader, and Blob.
/// Supports uncompressed ('raw') and zlib-compressed ('zlib_data') payloads.
/// </summary>
internal static class PbfBlockReader
{
	public const int MaxHeaderSize = 64 * 1024;      // 64 KiB
	public const int MaxBlobSize = 32 * 1024 * 1024;  // 32 MiB

	public readonly record struct BlockHeader(string Type, int DataSize);

	public static bool TryReadNextBlock(
		Stream stream,
		out string blockType,
		out byte[] payload)
	{
		blockType = string.Empty;
		payload = Array.Empty<byte>();

		// Probe one byte first so a padded file or a non-PBF stream is not mistaken for a block.
		int first = stream.ReadByte();
		if (first < 0)
			return false; // clean EOF

		byte[] lenBuf = new byte[4];
		lenBuf[0] = (byte)first;
		ReadExact(stream, lenBuf.AsSpan(1), "PBF block header size prefix");

		int headerSize = BinaryPrimitives.ReadInt32BigEndian(lenBuf);
		if (headerSize <= 0 || headerSize > MaxHeaderSize)
			throw new OsmFormatException($"PBF BlobHeader length {headerSize} is invalid or exceeds the {MaxHeaderSize} byte limit.");

		byte[] headerBuf = new byte[headerSize];
		ReadExact(stream, headerBuf, "PBF BlobHeader");

		BlockHeader header = DecodeBlobHeader(headerBuf);
		if (header.DataSize < 0 || header.DataSize > MaxBlobSize)
			throw new OsmFormatException($"PBF Blob datasize {header.DataSize} is invalid or exceeds the {MaxBlobSize} byte limit.");

		byte[] blobBuf = new byte[header.DataSize];
		ReadExact(stream, blobBuf, "PBF Blob");

		blockType = header.Type;
		payload = DecodeBlob(blobBuf);
		return true;
	}

	private static void ReadExact(Stream stream, byte[] buffer, string context)
	{
		ReadExact(stream, buffer.AsSpan(), context);
	}

	private static void ReadExact(Stream stream, Span<byte> buffer, string context)
	{
		int offset = 0;
		while (offset < buffer.Length)
		{
			int count = stream.Read(buffer[offset..]);
			if (count == 0)
				throw new OsmFormatException($"Truncated PBF stream while reading {context}: expected {buffer.Length} bytes, reached EOF at {offset}.");
			offset += count;
		}
	}

	private static BlockHeader DecodeBlobHeader(ReadOnlySpan<byte> buffer)
	{
		var reader = new ProtoReader(buffer);
		string type = string.Empty;
		int datasize = 0;

		while (reader.TryReadTag(out int fieldNumber, out WireType wireType))
		{
			switch (fieldNumber)
			{
				case 1 when wireType == WireType.LengthDelimited:
					type = reader.ReadString();
					break;
				case 2 when wireType == WireType.LengthDelimited:
					_ = reader.ReadBytes(); // indexdata (reserved)
					break;
				case 3 when wireType == WireType.Varint:
					datasize = reader.ReadVarint32();
					break;
				default:
					reader.Skip(wireType);
					break;
			}
		}

		if (string.IsNullOrEmpty(type))
			throw new OsmFormatException("Malformed PBF BlobHeader: missing required 'type' field.");

		return new BlockHeader(type, datasize);
	}

	private static byte[] DecodeBlob(ReadOnlySpan<byte> buffer)
	{
		var reader = new ProtoReader(buffer);
		int rawSize = -1;
		ReadOnlySpan<byte> rawData = default;
		ReadOnlySpan<byte> zlibData = default;

		while (reader.TryReadTag(out int fieldNumber, out WireType wireType))
		{
			switch (fieldNumber)
			{
				case 1 when wireType == WireType.LengthDelimited:
					rawData = reader.ReadBytes();
					break;
				case 2 when wireType == WireType.Varint:
					rawSize = reader.ReadVarint32();
					break;
				case 3 when wireType == WireType.LengthDelimited:
					zlibData = reader.ReadBytes();
					break;
				case 4:
					throw new OsmFormatException("PBF Blob uses unsupported 'lzma_data' compression.");
				case 5:
					throw new OsmFormatException("PBF Blob uses obsolete 'bzip2_data' compression.");
				case 6:
					throw new OsmFormatException("PBF Blob uses unsupported 'lz4_data' compression.");
				case 7:
					throw new OsmFormatException("PBF Blob uses unsupported 'zstd_data' compression.");
				default:
					reader.Skip(wireType);
					break;
			}
		}

		if (!rawData.IsEmpty)
		{
			return rawData.ToArray();
		}

		if (!zlibData.IsEmpty)
		{
			return DecompressZlib(zlibData, rawSize);
		}

		throw new OsmFormatException("Malformed PBF Blob: neither raw nor zlib_data payload present.");
	}

	private static byte[] DecompressZlib(ReadOnlySpan<byte> compressed, int expectedSize)
	{
		// ZLibStream handles the RFC 1950 zlib wrapper (header + deflate + adler32).
		// MemoryStream over a copy keeps this safe-mode friendly; blobs are at most 32 MiB.
		using var source = new MemoryStream(compressed.ToArray(), writable: false);
		using var zlib = new ZLibStream(source, CompressionMode.Decompress);

		if (expectedSize > 0 && expectedSize <= MaxBlobSize)
		{
			byte[] dest = new byte[expectedSize];
			int readTotal = 0;
			while (readTotal < expectedSize)
			{
				int r = zlib.Read(dest, readTotal, expectedSize - readTotal);
				if (r == 0)
					break;
				readTotal += r;
			}

			if (readTotal == expectedSize && zlib.ReadByte() == -1)
				return dest;

			// If size mismatched, fall back to expanding memory stream.
			using var oversized = new MemoryStream(Math.Max(readTotal, expectedSize));
			oversized.Write(dest, 0, readTotal);
			zlib.CopyTo(oversized);
			return oversized.ToArray();
		}

		using var ms = new MemoryStream(expectedSize > 0 ? expectedSize : 0);
		zlib.CopyTo(ms);
		return ms.ToArray();
	}
}
