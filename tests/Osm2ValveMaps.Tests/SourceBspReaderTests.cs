using System.Buffers.Binary;
using System.Text;

using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class SourceBspReaderTests
{
	[Fact]
	public void Reads_Synthetic_Source_Bsp20_With_Entity_Texture_And_Face()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		SourceBspFile bsp = SourceBspFile.Read(bytes);

		Assert.Equal(SourceBspFile.Version20, bsp.Version);
		Assert.Equal(bytes.Length, bsp.FileBytes);
		Assert.Equal(2, bsp.Entities.Count);
		Assert.Equal("worldspawn", bsp.Entities[0].ClassName);
		Assert.Equal("info_player_start", bsp.Entities[1].ClassName);
		Assert.Equal(new Vec3(64, 128, 16), bsp.Entities[1].Origin);

		Assert.Single(bsp.Planes);
		Assert.Single(bsp.TexInfos);
		Assert.Single(bsp.TexDatas);
		Assert.Single(bsp.Textures);
		Assert.Equal("DEV/DEV_MEASUREGENERIC01", bsp.Textures[0].Name);
		Assert.Equal(64, bsp.Textures[0].Width);
		Assert.Equal(32, bsp.Textures[0].Height);
		Assert.Equal("DEV/DEV_MEASUREGENERIC01", bsp.GetFaceTextureName(0));

		IReadOnlyList<Vec3> polygon = bsp.GetFaceVertices(0);
		Assert.Equal(3, polygon.Count);
		Vec3 normal = BspFile.NewellNormal(polygon);
		Assert.Equal(8192.0, Math.Abs(normal.Z), 3);

		var bounds = bsp.GetWorldBounds();
		Assert.Equal(-32, bounds.MinX);
		Assert.Equal(160, bounds.MaxX);
		Assert.Equal(-32, bounds.MinY);
		Assert.Equal(160, bounds.MaxY);
		Assert.Equal(0, bounds.MinZ);
		Assert.Equal(64, bounds.MaxZ);
	}

	[Fact]
	public void Accepts_Source_Version_19()
	{
		SourceBspFile bsp = SourceBspFile.Read(BuildSyntheticSourceBsp(SourceBspFile.Version19));
		Assert.Equal(SourceBspFile.Version19, bsp.Version);
	}

	[Fact]
	public void Rejects_Unsupported_Source_Version_With_Clear_Message()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), 21);
		InvalidDataException error = Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes));
		Assert.Contains("Source BSP version 21", error.Message);
		Assert.Contains("19 and 20", error.Message);
	}

	[Fact]
	public void Rejects_GoldSrc_Version_In_Source_Reader()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), 30);
		InvalidDataException error = Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes));
		Assert.Contains("version 30", error.Message);
		Assert.Contains("19 and 20", error.Message);
	}

	[Fact]
	public void Rejects_Truncated_Source_Header_And_Lump_Outside_File()
	{
		Assert.Throws<InvalidDataException>(() => SourceBspFile.Read([]));
		Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(new byte[100]));

		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8 + SourceBspFile.LumpFaces * 16 + 4), 1_000_000);
		Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes));
		Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(Encoding.ASCII.GetBytes("NOTBSP")));
	}

	[Fact]
	public void Rejects_Face_Lump_With_Wrong_Record_Size()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int facesEntry = 8 + SourceBspFile.LumpFaces * SourceBspFile.LumpEntrySize;
		int facesLength = BitConverter.ToInt32(bytes, facesEntry + 4);
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(facesEntry + 4), facesLength - 3);
		InvalidDataException error = Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes));
		Assert.Contains("faces", error.Message);
	}

	[Fact]
	public void Rejects_Compressed_Source_Lump()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int facesEntry = 8 + SourceBspFile.LumpFaces * SourceBspFile.LumpEntrySize;
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(facesEntry + 12), 4096);
		InvalidDataException error = Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes));
		Assert.Contains("compressed", error.Message);
	}

	[Fact]
	public void Rejects_Invalid_TexData_String_Table_Offset()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int tableOffset = BitConverter.ToInt32(bytes, 8 + SourceBspFile.LumpTexDataStringTable * SourceBspFile.LumpEntrySize);
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(tableOffset), 9999);
		InvalidDataException error = Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes));
		Assert.Contains("string table", error.Message);
	}

	[Fact]
	public void Handles_Zero_And_MinValue_SurfEdge_As_Clear_Error()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int surfEdgeOffset = BitConverter.ToInt32(bytes, 8 + SourceBspFile.LumpSurfEdges * SourceBspFile.LumpEntrySize);
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(surfEdgeOffset), 0);
		InvalidDataException error = Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes));
		Assert.Contains("surfedge", error.Message);

		byte[] bytes2 = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int surfEdgeOffset2 = BitConverter.ToInt32(bytes2, 8 + SourceBspFile.LumpSurfEdges * SourceBspFile.LumpEntrySize);
		BinaryPrimitives.WriteInt32LittleEndian(bytes2.AsSpan(surfEdgeOffset2), int.MinValue);
		InvalidDataException error2 = Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes2));
		Assert.Contains("surfedge", error2.Message);
	}

	[Fact]
	public void Reads_Leaf_Version_1_With_32_Byte_Records()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20, leafVersion: 1);
		SourceBspFile bsp = SourceBspFile.Read(bytes);
		Assert.Single(bsp.Leaves);
		Assert.Equal((short)-1, bsp.Leaves[0].Cluster);
	}

	[Fact]
	public void Rejects_Unsupported_Leaf_Lump_Version()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int leafEntry = 8 + SourceBspFile.LumpLeaves * SourceBspFile.LumpEntrySize;
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(leafEntry + 8), 2);
		InvalidDataException error = Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes));
		Assert.Contains("leaves", error.Message);
		Assert.Contains("version 2", error.Message);
	}

	[Fact]
	public void Keeps_All_Four_Face_Styles_And_Counts_Active_Styles()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int faceOffset = BitConverter.ToInt32(bytes, 8 + SourceBspFile.LumpFaces * SourceBspFile.LumpEntrySize);
		bytes[faceOffset + 16] = 0;
		bytes[faceOffset + 17] = 1;
		bytes[faceOffset + 18] = 2;
		bytes[faceOffset + 19] = 255;
		SourceBspFile bsp = SourceBspFile.Read(bytes);
		Assert.Equal(0xFF020100u, bsp.Faces[0].Styles);
		Assert.Equal(3, bsp.Faces[0].ActiveStyleCount);
	}

	[Fact]
	public void Masks_Primitive_Count_And_Reads_Disable_Dynamic_Shadows_Flag()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int faceOffset = BitConverter.ToInt32(bytes, 8 + SourceBspFile.LumpFaces * SourceBspFile.LumpEntrySize);
		BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(faceOffset + 48), 0x8005);
		SourceBspFile bsp = SourceBspFile.Read(bytes);
		Assert.Equal(5, bsp.Faces[0].PrimitiveCount);
		Assert.True(bsp.Faces[0].DisableDynamicShadows);
	}

	[Fact]
	public void Rejects_TexData_String_Without_Nul_Terminator()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int stringOffset = BitConverter.ToInt32(bytes, 8 + SourceBspFile.LumpTexDataStringData * SourceBspFile.LumpEntrySize);
		int stringLength = BitConverter.ToInt32(bytes, 8 + SourceBspFile.LumpTexDataStringData * SourceBspFile.LumpEntrySize + 4);
		bytes[stringOffset + stringLength - 1] = (byte)'X';
		InvalidDataException error = Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes));
		Assert.Contains("NUL-terminated", error.Message);
	}

	[Fact]
	public void Rejects_Broken_Face_TexInfo_Reference()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int faceOffset = BitConverter.ToInt32(bytes, 8 + SourceBspFile.LumpFaces * SourceBspFile.LumpEntrySize);
		BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(faceOffset + 10), 5);
		InvalidDataException error = Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes));
		Assert.Contains("texinfo", error.Message);
	}

	[Fact]
	public void Rejects_Broken_Node_Child_Reference()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int nodeOffset = BitConverter.ToInt32(bytes, 8 + SourceBspFile.LumpNodes * SourceBspFile.LumpEntrySize);
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(nodeOffset + 4), 5);
		InvalidDataException error = Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes));
		Assert.Contains("node 0", error.Message);
	}

	[Fact]
	public void Rejects_Broken_Leaf_Face_Reference()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int leafOffset = BitConverter.ToInt32(bytes, 8 + SourceBspFile.LumpLeaves * SourceBspFile.LumpEntrySize);
		BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(leafOffset + 20), 7);
		InvalidDataException error = Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes));
		Assert.Contains("leafface", error.Message);
	}

	[Fact]
	public void Rejects_Broken_Model_Face_Range()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int modelOffset = BitConverter.ToInt32(bytes, 8 + SourceBspFile.LumpModels * SourceBspFile.LumpEntrySize);
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(modelOffset + 44), 5);
		InvalidDataException error = Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes));
		Assert.Contains("model 0", error.Message);
	}

	[Fact]
	public void Rejects_Broken_Edge_Vertex_Reference()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int edgesOffset = BitConverter.ToInt32(bytes, 8 + SourceBspFile.LumpEdges * SourceBspFile.LumpEntrySize);
		BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(edgesOffset + 4), 99);
		InvalidDataException error = Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes));
		Assert.Contains("edge 1", error.Message);
	}

	[Fact]
	public void Flags_Compressed_Visibility_And_Lighting_Lumps()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int visibilityEntry = 8 + SourceBspFile.LumpVisibility * SourceBspFile.LumpEntrySize;
		int lightingEntry = 8 + SourceBspFile.LumpLighting * SourceBspFile.LumpEntrySize;
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(visibilityEntry + 12), 100);
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(lightingEntry + 12), 200);
		SourceBspFile bsp = SourceBspFile.Read(bytes);
		Assert.True(bsp.VisibilityCompressed);
		Assert.True(bsp.LightingCompressed);
		Assert.Equal(1, bsp.VisibilityBytes);
		Assert.Equal(6, bsp.LightingBytes);
	}

	[Fact]
	public void Rejects_Out_Of_Range_TexData_Name_Index()
	{
		byte[] bytes = BuildSyntheticSourceBsp(SourceBspFile.Version20);
		int texDataOffset = BitConverter.ToInt32(bytes, 8 + SourceBspFile.LumpTexData * SourceBspFile.LumpEntrySize);
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(texDataOffset + 12), 5);
		Assert.Throws<InvalidDataException>(() => SourceBspFile.Read(bytes));
	}

	private static byte[] BuildSyntheticSourceBsp(int version, int leafVersion = 0)
	{
		byte[][] lumps = new byte[SourceBspFile.LumpCount][];
		for (int i = 0; i < lumps.Length; i++)
			lumps[i] = [];

		lumps[SourceBspFile.LumpEntities] = Encoding.ASCII.GetBytes(
			"{\n\"classname\" \"worldspawn\"\n\"mapversion\" \"1\"\n}\0" +
			"{\n\"classname\" \"info_player_start\"\n\"origin\" \"64 128 16\"\n}\0");

		byte[] plane = new byte[SourceBspFile.PlaneSize];
		BinaryPrimitives.WriteSingleLittleEndian(plane.AsSpan(8), 1f);
		BinaryPrimitives.WriteSingleLittleEndian(plane.AsSpan(12), 0f);
		BinaryPrimitives.WriteInt32LittleEndian(plane.AsSpan(16), 2);
		lumps[SourceBspFile.LumpPlanes] = plane;

		byte[] texData = new byte[SourceBspFile.TexDataSize];
		BinaryPrimitives.WriteInt32LittleEndian(texData.AsSpan(12), 0);
		BinaryPrimitives.WriteInt32LittleEndian(texData.AsSpan(16), 64);
		BinaryPrimitives.WriteInt32LittleEndian(texData.AsSpan(20), 32);
		BinaryPrimitives.WriteInt32LittleEndian(texData.AsSpan(24), 64);
		BinaryPrimitives.WriteInt32LittleEndian(texData.AsSpan(28), 32);
		lumps[SourceBspFile.LumpTexData] = texData;

		float[] vertices = [0, 0, 0, 128, 0, 0, 0, 128, 0];
		byte[] vertexBytes = new byte[vertices.Length * 4];
		for (int i = 0; i < vertices.Length; i++)
			BinaryPrimitives.WriteSingleLittleEndian(vertexBytes.AsSpan(i * 4), vertices[i]);
		lumps[SourceBspFile.LumpVertices] = vertexBytes;

		lumps[SourceBspFile.LumpVisibility] = [0];

		byte[] node = new byte[SourceBspFile.NodeSize];
		BinaryPrimitives.WriteInt32LittleEndian(node.AsSpan(0), 0);
		BinaryPrimitives.WriteInt32LittleEndian(node.AsSpan(4), -1);
		BinaryPrimitives.WriteInt32LittleEndian(node.AsSpan(8), -1);
		BinaryPrimitives.WriteUInt16LittleEndian(node.AsSpan(24), 0);
		BinaryPrimitives.WriteUInt16LittleEndian(node.AsSpan(26), 1);
		lumps[SourceBspFile.LumpNodes] = node;

		byte[] texInfo = new byte[SourceBspFile.TexInfoSize];
		BinaryPrimitives.WriteSingleLittleEndian(texInfo.AsSpan(0), 1f);
		BinaryPrimitives.WriteInt32LittleEndian(texInfo.AsSpan(68), 0);
		lumps[SourceBspFile.LumpTexInfo] = texInfo;

		byte[] face = new byte[SourceBspFile.FaceSize];
		BinaryPrimitives.WriteUInt16LittleEndian(face.AsSpan(0), 0);
		BinaryPrimitives.WriteInt32LittleEndian(face.AsSpan(4), 0);
		BinaryPrimitives.WriteInt16LittleEndian(face.AsSpan(8), 3);
		BinaryPrimitives.WriteInt16LittleEndian(face.AsSpan(10), 0);
		BinaryPrimitives.WriteInt32LittleEndian(face.AsSpan(20), -1);
		lumps[SourceBspFile.LumpFaces] = face;

		lumps[SourceBspFile.LumpLighting] = [1, 2, 3, 4, 5, 6];

		byte[] leaf = new byte[leafVersion == 1 ? 32 : SourceBspFile.LeafSize];
		BinaryPrimitives.WriteInt32LittleEndian(leaf.AsSpan(0), -1);
		BinaryPrimitives.WriteInt32LittleEndian(leaf.AsSpan(4), -1);
		lumps[SourceBspFile.LumpLeaves] = leaf;

		byte[] edges = new byte[SourceBspFile.EdgeSize * 4];
		BinaryPrimitives.WriteUInt16LittleEndian(edges.AsSpan(0), 0);
		BinaryPrimitives.WriteUInt16LittleEndian(edges.AsSpan(2), 0);
		BinaryPrimitives.WriteUInt16LittleEndian(edges.AsSpan(4), 0);
		BinaryPrimitives.WriteUInt16LittleEndian(edges.AsSpan(6), 1);
		BinaryPrimitives.WriteUInt16LittleEndian(edges.AsSpan(8), 1);
		BinaryPrimitives.WriteUInt16LittleEndian(edges.AsSpan(10), 2);
		BinaryPrimitives.WriteUInt16LittleEndian(edges.AsSpan(12), 2);
		BinaryPrimitives.WriteUInt16LittleEndian(edges.AsSpan(14), 0);
		lumps[SourceBspFile.LumpEdges] = edges;

		byte[] surfEdges = new byte[4 * 3];
		BinaryPrimitives.WriteInt32LittleEndian(surfEdges.AsSpan(0), 1);
		BinaryPrimitives.WriteInt32LittleEndian(surfEdges.AsSpan(4), 2);
		BinaryPrimitives.WriteInt32LittleEndian(surfEdges.AsSpan(8), 3);
		lumps[SourceBspFile.LumpSurfEdges] = surfEdges;

		byte[] model = new byte[SourceBspFile.ModelSize];
		BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(0), -32f);
		BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(4), -32f);
		BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(8), 0f);
		BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(12), 160f);
		BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(16), 160f);
		BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(20), 64f);
		BinaryPrimitives.WriteInt32LittleEndian(model.AsSpan(36), 0);
		BinaryPrimitives.WriteInt32LittleEndian(model.AsSpan(40), 0);
		BinaryPrimitives.WriteInt32LittleEndian(model.AsSpan(44), 1);
		lumps[SourceBspFile.LumpModels] = model;

		lumps[SourceBspFile.LumpTexDataStringData] = Encoding.ASCII.GetBytes("DEV/DEV_MEASUREGENERIC01\0");
		byte[] stringTable = new byte[4];
		BinaryPrimitives.WriteInt32LittleEndian(stringTable.AsSpan(0), 0);
		lumps[SourceBspFile.LumpTexDataStringTable] = stringTable;

		byte[] result = Assemble(version, lumps);
		if (leafVersion != 0)
			BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(8 + SourceBspFile.LumpLeaves * SourceBspFile.LumpEntrySize + 8), leafVersion);
		return result;
	}

	private static byte[] Assemble(int version, byte[][] lumps)
	{
		int offset = SourceBspFile.HeaderBytes;
		int total = offset + lumps.Sum(lump => lump.Length);
		byte[] result = new byte[total];
		result[0] = (byte)'V';
		result[1] = (byte)'B';
		result[2] = (byte)'S';
		result[3] = (byte)'P';
		BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(4), version);
		offset = SourceBspFile.HeaderBytes;
		for (int i = 0; i < SourceBspFile.LumpCount; i++)
		{
			int entry = 8 + i * SourceBspFile.LumpEntrySize;
			BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(entry), offset);
			BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(entry + 4), lumps[i].Length);
			BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(entry + 8), 0);
			BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(entry + 12), 0);
			lumps[i].CopyTo(result.AsSpan(offset));
			offset += lumps[i].Length;
		}
		return result;
	}
}
