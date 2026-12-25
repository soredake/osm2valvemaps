using System.Buffers.Binary;
using System.IO.Compression;
using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class OsmPbfReaderTests
{
	// ---------------------------------------------------------------- encoder

	private sealed class ProtoBuilder
	{
		private readonly MemoryStream _buffer = new();

		public byte[] ToArray() => _buffer.ToArray();

		public ProtoBuilder Varint(int field, ulong value)
		{
			Tag(field, 0);
			RawVarint(value);
			return this;
		}

		public ProtoBuilder String(int field, string value)
			=> Bytes(field, System.Text.Encoding.UTF8.GetBytes(value));

		public ProtoBuilder Bytes(int field, byte[] payload)
		{
			Tag(field, 2);
			RawVarint((ulong)payload.Length);
			_buffer.Write(payload);
			return this;
		}

		public ProtoBuilder Message(int field, ProtoBuilder nested) => Bytes(field, nested.ToArray());

		public ProtoBuilder PackedSInt64(int field, IEnumerable<long> values)
		{
			var packed = new ProtoBuilder();
			foreach (long value in values)
				packed.RawVarint(ZigZag(value));
			return Bytes(field, packed.ToArray());
		}

		public ProtoBuilder PackedUInt32(int field, IEnumerable<uint> values)
		{
			var packed = new ProtoBuilder();
			foreach (uint value in values)
				packed.RawVarint(value);
			return Bytes(field, packed.ToArray());
		}

		public ProtoBuilder PackedInt32(int field, IEnumerable<int> values)
		{
			var packed = new ProtoBuilder();
			foreach (int value in values)
				packed.RawVarint((ulong)(long)value);
			return Bytes(field, packed.ToArray());
		}

		public void RawVarint(ulong value)
		{
			while (value >= 0x80)
			{
				_buffer.WriteByte((byte)(value | 0x80));
				value >>= 7;
			}
			_buffer.WriteByte((byte)value);
		}

		private void Tag(int field, int wireType) => RawVarint((ulong)((field << 3) | wireType));

		internal static ulong ZigZag(long value) => (ulong)((value << 1) ^ (value >> 63));
	}

	private static byte[] Frame(string type, byte[] payload, bool compress)
	{
		var blob = new ProtoBuilder();
		if (compress)
		{
			using var output = new MemoryStream();
			using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
				zlib.Write(payload);
			blob.Bytes(3, output.ToArray()).Varint(2, (ulong)payload.Length);
		}
		else
		{
			blob.Bytes(1, payload);
		}

		byte[] blobBytes = blob.ToArray();
		byte[] header = new ProtoBuilder()
			.String(1, type)
			.Bytes(2, [0x0A]) // indexdata: opaque, present to exercise field skipping
			.Varint(3, (ulong)blobBytes.Length)
			.ToArray();

		using var framed = new MemoryStream();
		Span<byte> prefix = stackalloc byte[4];
		BinaryPrimitives.WriteInt32BigEndian(prefix, header.Length);
		framed.Write(prefix);
		framed.Write(header);
		framed.Write(blobBytes);
		return framed.ToArray();
	}

	internal static byte[] HeaderBlock(params string[] requiredFeatures)
	{
		var header = new ProtoBuilder();
		foreach (string feature in requiredFeatures)
			header.String(4, feature); // required_features: repeated string
		return Frame("OSMHeader", header.ToArray(), compress: true);
	}

	private static ProtoBuilder PrimitiveBlock(int granularity, ProtoBuilder group, IEnumerable<string> strings)
	{
		var table = new ProtoBuilder();
		foreach (string entry in strings)
			table.String(1, entry);
		var block = new ProtoBuilder()
			.Message(1, table)
			.Message(2, group)
			.Varint(17, (ulong)granularity);
		return block;
	}

	/// <summary>A square building (4 nodes, 4 refs) encoded as DenseNodes plus one Way.</summary>
	internal static byte[] SquareBuildingBlock(int granularity = 100, bool compress = true)
	{
		// Raw offsets are fixed for granularity 100; a coarser granularity scales them up 10x.
		long Scale(double degrees) => (long)Math.Round(degrees * 1_000_000_000.0 / 100.0);

		long lat0 = Scale(0.0);
		long lat1 = Scale(0.0001);
		long lon0 = Scale(0.0);
		long lon1 = Scale(0.0001);

		// A non-degenerate square: (0,0) (0,lat1) (lat1,lat1) (lat1,0), delta coded.
		var dense = new ProtoBuilder()
			.PackedSInt64(1, [1, 1, 1, 1]) // delta ids: 1,2,3,4
			.PackedSInt64(8, [lat0, lat1 - lat0, 0, lat0 - lat1]) // 0, .0001, .0001, 0
			.PackedSInt64(9, [lon0, 0, lon1 - lon0, 0]); // 0, 0, .0001, .0001

		var way = new ProtoBuilder()
			.Varint(1, 10)
			.PackedUInt32(2, [1]) // "building"
			.PackedUInt32(3, [2]) // "yes"
			.PackedSInt64(8, [1, 1, 1, 1, -3]); // 1,2,3,4,1 (delta coded, closed ring)

		var group = new ProtoBuilder()
			.Message(2, dense)
			.Message(3, way);

		// Index 0 of the string table is the empty string in real files, so keys/values count from 0.
		var block = PrimitiveBlock(granularity, group, ["", "building", "yes"]);
		return Frame("OSMData", block.ToArray(), compress);
	}

	internal static byte[] TinyPbf(params byte[][] parts) => parts.SelectMany(p => p).ToArray();

	// ------------------------------------------------------------------ tests

	[Fact]
	public void LoadPbf_ReadsDenseNodesAndBuilding()
	{
		byte[] pbf = TinyPbf(
			HeaderBlock("OsmSchema-V0.6", "DenseNodes"),
			SquareBuildingBlock());

		// Framing sanity: both blocks must decode with the expected types and sizes.
		using (var framing = new MemoryStream(pbf))
		{
			Assert.True(Osm2ValveMaps.Core.PbfBlockReader.TryReadNextBlock(framing, out string headerType, out byte[] headerPayload));
			Assert.Equal("OSMHeader", headerType);
			Assert.True(headerPayload.Length > 0);
			Assert.True(Osm2ValveMaps.Core.PbfBlockReader.TryReadNextBlock(framing, out string dataType, out byte[] dataPayload));
			Assert.Equal("OSMData", dataType);
			Assert.True(dataPayload.Length > 0);
		}

		using var stream = new MemoryStream(pbf);
		OsmMap map = OsmReader.Load(stream);

		Assert.Equal("0.6", map.Version);
		Assert.Equal(4, map.Nodes.Count);
		Assert.True(map.BoundsDerivedFromNodes);
		OsmBuilding building = Assert.Single(map.Buildings);
		Assert.Equal(10, building.Id);
		Assert.Equal(new long[] { 1, 2, 3, 4 }, building.NodeIds);
		Assert.Equal(3.0, building.Height); // one default level
	}

	[Fact]
	public void LoadPbf_ReadsHeaderBBoxWithoutDeriving()
	{
		var header = new ProtoBuilder();
		static ulong Zig(long value) => (ulong)((value << 1) ^ (value >> 63));
		header.Message(1, new ProtoBuilder() // HeaderBBox: nanodegrees, sint64
			.Varint(1, Zig(-1_000_000_000L))  // left   = -1.0°
			.Varint(2, Zig(2_000_000_000L))   // right  =  2.0°
			.Varint(3, Zig(3_000_000_000L))   // top    =  3.0°
			.Varint(4, Zig(-4_000_000_000L))); // bottom = -4.0°
		header.String(4, "OsmSchema-V0.6").String(4, "DenseNodes").String(16, "test-writer");

		byte[] pbf = TinyPbf(
			Frame("OSMHeader", header.ToArray(), compress: true),
			SquareBuildingBlock());

		using var stream = new MemoryStream(pbf);
		OsmMap map = OsmReader.Load(stream);

		Assert.False(map.BoundsDerivedFromNodes);
		Assert.Equal(-4.0, map.Bounds.MinLat);
		Assert.Equal(3.0, map.Bounds.MaxLat);
		Assert.Equal(-1.0, map.Bounds.MinLon);
		Assert.Equal(2.0, map.Bounds.MaxLon);
	}

	[Fact]
	public void LoadPbf_HonoursGranularity()
	{
		// With granularity 1000 the same raw offsets are ten times larger.
		byte[] pbf = TinyPbf(
			HeaderBlock("OsmSchema-V0.6", "DenseNodes"),
			SquareBuildingBlock(granularity: 1000));

		using var stream = new MemoryStream(pbf);
		OsmMap map = OsmReader.Load(stream);

		Assert.Equal(4, map.Nodes.Count);
		Assert.InRange(map.Bounds.MaxLat, 0.00099, 0.00101);	}

	[Fact]
	public void LoadPbf_PathsAreDetectedFromExtension()
	{
		string directory = Path.Combine(Path.GetTempPath(), "osm2valvemaps-pbf-tests");
		Directory.CreateDirectory(directory);
		string path = Path.Combine(directory, $"square-{Guid.NewGuid():N}.osm.pbf");
		File.WriteAllBytes(path, TinyPbf(
			HeaderBlock("OsmSchema-V0.6", "DenseNodes"),
			SquareBuildingBlock()));

		try
		{
			OsmMap map = OsmReader.Load(path);
			Assert.Single(map.Buildings);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void LoadPbf_RefusesHistoryFiles()
	{
		byte[] pbf = TinyPbf(
			HeaderBlock("OsmSchema-V0.6", "DenseNodes", "HistoricalInformation"),
			SquareBuildingBlock());

		using var stream = new MemoryStream(pbf);
		OsmFormatException error = Assert.Throws<OsmFormatException>(() => OsmReader.Load(stream));
		Assert.Contains("history", error.Message, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public void LoadPbf_RejectsUnknownRequiredFeature()
	{
		byte[] pbf = TinyPbf(
			HeaderBlock("OsmSchema-V0.6", "FutureFeature"),
			SquareBuildingBlock());

		using var stream = new MemoryStream(pbf);
		OsmFormatException error = Assert.Throws<OsmFormatException>(() => OsmReader.Load(stream));
		Assert.Contains("FutureFeature", error.Message);
	}

	[Fact]
	public void LoadPbf_RejectsTruncatedFile()
	{
		byte[] pbf = TinyPbf(
			HeaderBlock("OsmSchema-V0.6", "DenseNodes"),
			SquareBuildingBlock());

		using var stream = new MemoryStream(pbf[..^12]);
		Assert.Throws<OsmFormatException>(() => OsmReader.Load(stream));
	}
}
