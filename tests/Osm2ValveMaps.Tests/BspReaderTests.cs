using System.Buffers.Binary;
using System.Text;

using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class BspReaderTests
{
	[Fact]
	public void Reads_Synthetic_GoldSrc_Bsp_With_Entity_Texture_And_Face()
	{
		byte[] bytes = BuildSyntheticBsp();
		BspFile bsp = BspFile.Read(bytes);

		Assert.Equal(BspFile.GoldSrcVersion, bsp.Version);
		Assert.Equal(bytes.Length, bsp.FileBytes);
		Assert.Equal(2, bsp.Entities.Count);
		Assert.Equal("worldspawn", bsp.Entities[0].ClassName);
		Assert.Equal("info_player_start", bsp.Entities[1].ClassName);
		Assert.Equal(new Vec3(32, 64, 8), bsp.Entities[1].Origin);

		Assert.Single(bsp.Planes);
		Assert.Equal(96f, bsp.Planes[0].Dist);
		Assert.Single(bsp.Faces);
		Assert.Single(bsp.TexInfos);
		Assert.Single(bsp.Textures);
		Assert.Equal("TEST", bsp.Textures[0].Name);
		Assert.Equal(32, bsp.Textures[0].Width);
		Assert.Equal(16, bsp.Textures[0].Height);
		Assert.Equal("TEST", bsp.GetFaceTextureName(0));

		IReadOnlyList<Vec3> polygon = bsp.GetFaceVertices(0);
		Assert.Equal(3, polygon.Count);
		Vec3 normal = BspFile.NewellNormal(polygon);
		Assert.Equal(8192.0, Math.Abs(normal.Z), 3);
		Assert.Single(bsp.Models);
		Assert.Equal(1, bsp.Models[0].FaceCount);
	}

	[Fact]
	public void GoldSrc_Leaf_Records_Are_28_Bytes()
	{
		// GoldSrc dleaf_t is 28 bytes; a 40-byte reader rejects real compiled BSPs.
		Assert.Equal(28, BspFile.LeafSize);
		byte[] bytes = BuildSyntheticBsp();
		Assert.Single(BspFile.Read(bytes).Leaves);
	}

	[Fact]
	public void Rejects_Non_GoldSrc_Versions_With_A_Clear_Message()
	{
		byte[] bytes = BuildSyntheticBsp();
		BinaryPrimitives.WriteInt32LittleEndian(bytes, 20);
		InvalidDataException error = Assert.Throws<InvalidDataException>(() => BspFile.Read(bytes));
		Assert.Contains("Source-engine BSP", error.Message);
		Assert.Contains("30", error.Message);
	}

	[Fact]
	public void Rejects_Lump_Outside_File()
	{
		byte[] bytes = BuildSyntheticBsp();
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4 + 7 * 8 + 4), 1_000_000);
		Assert.Throws<InvalidDataException>(() => BspFile.Read(bytes));
	}

	[Fact]
	public void Parses_Entities_With_Quoted_Values()
	{
		List<BspEntity> entities = BspFile.ParseEntities("{\n\"classname\" \"trigger_changelevel\"\n\"map\" \"tile_002\"\n}\0");
		BspEntity entity = Assert.Single(entities);
		Assert.Equal("trigger_changelevel", entity.ClassName);
		Assert.Equal("tile_002", entity.KeyValues["map"]);
		Assert.Null(entity.Origin);
	}

	private static byte[] BuildSyntheticBsp()
	{
		byte[][] lumps = new byte[BspFile.LumpCount][];

		byte[] entities = Encoding.ASCII.GetBytes(
			"{\n\"classname\" \"worldspawn\"\n\"wad\" \"\"\n}\0" +
			"{\n\"classname\" \"info_player_start\"\n\"origin\" \"32 64 8\"\n}\0");
		lumps[BspFile.LumpEntities] = entities;

		byte[] plane = new byte[BspFile.PlaneSize];
		BinaryPrimitives.WriteSingleLittleEndian(plane.AsSpan(8), 1f);
		BinaryPrimitives.WriteSingleLittleEndian(plane.AsSpan(12), 96f);
		BinaryPrimitives.WriteInt32LittleEndian(plane.AsSpan(16), 2);
		lumps[BspFile.LumpPlanes] = plane;

		// Texture lump: count=1, offset=8, miptex header at 8 (40 bytes) + 8 bytes of payload.
		byte[] textures = new byte[8 + 40 + 8];
		BinaryPrimitives.WriteInt32LittleEndian(textures.AsSpan(0), 1);
		BinaryPrimitives.WriteInt32LittleEndian(textures.AsSpan(4), 8);
		Encoding.ASCII.GetBytes("TEST").CopyTo(textures.AsSpan(8));
		BinaryPrimitives.WriteInt32LittleEndian(textures.AsSpan(8 + 16), 32);
		BinaryPrimitives.WriteInt32LittleEndian(textures.AsSpan(8 + 20), 16);
		BinaryPrimitives.WriteInt32LittleEndian(textures.AsSpan(8 + 24), 40);
		lumps[BspFile.LumpTextures] = textures;

		float[] vertices = [0, 0, 0, 128, 0, 0, 0, 128, 0];
		byte[] vertexBytes = new byte[vertices.Length * 4];
		for (int i = 0; i < vertices.Length; i++)
			BinaryPrimitives.WriteSingleLittleEndian(vertexBytes.AsSpan(i * 4), vertices[i]);
		lumps[BspFile.LumpVertices] = vertexBytes;
		lumps[BspFile.LumpVisibility] = [0];

		byte[] node = new byte[BspFile.NodeSize];
		BinaryPrimitives.WriteInt32LittleEndian(node.AsSpan(0), 0);
		BinaryPrimitives.WriteInt16LittleEndian(node.AsSpan(4), -1);
		BinaryPrimitives.WriteInt16LittleEndian(node.AsSpan(6), -1);
		BinaryPrimitives.WriteUInt16LittleEndian(node.AsSpan(20), 0);
		BinaryPrimitives.WriteUInt16LittleEndian(node.AsSpan(22), 1);
		lumps[BspFile.LumpNodes] = node;

		byte[] texInfo = new byte[BspFile.TexInfoSize];
		BinaryPrimitives.WriteSingleLittleEndian(texInfo.AsSpan(0), 1f);
		BinaryPrimitives.WriteInt32LittleEndian(texInfo.AsSpan(32), 0);
		lumps[BspFile.LumpTexInfo] = texInfo;

		byte[] face = new byte[BspFile.FaceSize];
		BinaryPrimitives.WriteInt16LittleEndian(face.AsSpan(0), 0);
		BinaryPrimitives.WriteInt32LittleEndian(face.AsSpan(4), 0);
		BinaryPrimitives.WriteInt16LittleEndian(face.AsSpan(8), 3);
		BinaryPrimitives.WriteInt16LittleEndian(face.AsSpan(10), 0);
		BinaryPrimitives.WriteInt32LittleEndian(face.AsSpan(16), -1);
		lumps[BspFile.LumpFaces] = face;

		lumps[BspFile.LumpLighting] = [1, 2, 3, 4];

		byte[] clipNode = new byte[BspFile.ClipNodeSize];
		BinaryPrimitives.WriteInt32LittleEndian(clipNode.AsSpan(0), 0);
		BinaryPrimitives.WriteInt16LittleEndian(clipNode.AsSpan(4), -2);
		BinaryPrimitives.WriteInt16LittleEndian(clipNode.AsSpan(6), -2);
		lumps[BspFile.LumpClipNodes] = clipNode;

		byte[] leaf = new byte[BspFile.LeafSize];
		BinaryPrimitives.WriteInt32LittleEndian(leaf.AsSpan(0), -1);
		BinaryPrimitives.WriteInt32LittleEndian(leaf.AsSpan(4), -1);
		lumps[BspFile.LumpLeaves] = leaf;

		byte[] marks = new byte[2];
		BinaryPrimitives.WriteUInt16LittleEndian(marks.AsSpan(0), 0);
		lumps[BspFile.LumpMarkSurfaces] = marks;

		byte[] edges = new byte[BspFile.EdgeSize * 3];
		BinaryPrimitives.WriteUInt16LittleEndian(edges.AsSpan(0), 0);
		BinaryPrimitives.WriteUInt16LittleEndian(edges.AsSpan(2), 1);
		BinaryPrimitives.WriteUInt16LittleEndian(edges.AsSpan(4), 1);
		BinaryPrimitives.WriteUInt16LittleEndian(edges.AsSpan(6), 2);
		BinaryPrimitives.WriteUInt16LittleEndian(edges.AsSpan(8), 2);
		BinaryPrimitives.WriteUInt16LittleEndian(edges.AsSpan(10), 0);
		lumps[BspFile.LumpEdges] = edges;

		byte[] surfEdges = new byte[4 * 3];
		BinaryPrimitives.WriteInt32LittleEndian(surfEdges.AsSpan(0), 0);
		BinaryPrimitives.WriteInt32LittleEndian(surfEdges.AsSpan(4), 1);
		BinaryPrimitives.WriteInt32LittleEndian(surfEdges.AsSpan(8), 2);
		lumps[BspFile.LumpSurfEdges] = surfEdges;

		byte[] model = new byte[BspFile.ModelSize];
		BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(12), 128f);
		BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(16), 128f);
		BinaryPrimitives.WriteInt32LittleEndian(model.AsSpan(60), 1);
		lumps[BspFile.LumpModels] = model;

		int headerSize = 4 + BspFile.LumpCount * 8;
		int total = headerSize + lumps.Sum(lump => lump.Length);
		byte[] result = new byte[total];
		BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(0), BspFile.GoldSrcVersion);
		int offset = headerSize;
		for (int i = 0; i < BspFile.LumpCount; i++)
		{
			BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(4 + i * 8), offset);
			BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(4 + i * 8 + 4), lumps[i].Length);
			lumps[i].CopyTo(result.AsSpan(offset));
			offset += lumps[i].Length;
		}
		return result;
	}
}
