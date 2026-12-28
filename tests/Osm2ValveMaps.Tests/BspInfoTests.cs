using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

using Osm2ValveMaps.Core;
using BspInfoProgram = Osm2ValveMaps.BspInfo.Program;

namespace Osm2ValveMaps.Tests;

public sealed class BspInfoTests
{
	[Theory]
	[InlineData(19)]
	[InlineData(20)]
	public void BspInfo_Reads_Source_Vbsp_Json_For_Supported_Versions(int version)
	{
		byte[] bytes = BuildSourceBsp(version);
		string path = WriteTempBsp(bytes);
		try
		{
			(int code, string stdout, string stderr) = RunBspInfo(path, "--json");
			Assert.Equal(0, code);
			Assert.Equal("", stderr);

			using JsonDocument doc = JsonDocument.Parse(stdout);
			JsonElement root = doc.RootElement;
			Assert.Equal("source", root.GetProperty("format").GetString());
			Assert.Equal(version, root.GetProperty("version").GetInt32());
			Assert.Equal($"Source VBSP {version}", root.GetProperty("versionName").GetString());
			Assert.Equal(1, root.GetProperty("models").GetInt32());
			Assert.Equal(2, root.GetProperty("entities").GetInt32());
			Assert.Equal(1, root.GetProperty("geometry").GetProperty("faces").GetInt32());
			Assert.Equal(1, root.GetProperty("geometry").GetProperty("worldFaces").GetInt32());
			Assert.Equal(1, root.GetProperty("textures").GetInt32());
			Assert.Equal(64, root.GetProperty("bounds").GetProperty("maxX").GetDouble());
			Assert.Equal(128, root.GetProperty("bounds").GetProperty("maxY").GetDouble());
			Assert.Equal(2, root.GetProperty("entityCounts").GetArrayLength());

			JsonElement texture = root.GetProperty("textureStats")[0];
			Assert.Equal("DEV/DEV_MEASUREGENERIC01", texture.GetProperty("name").GetString());
			Assert.Equal(64, texture.GetProperty("width").GetInt32());
			Assert.Equal(32, texture.GetProperty("height").GetInt32());
			Assert.Equal(1, texture.GetProperty("faces").GetInt32());
			Assert.Equal(0, root.GetProperty("warnings").GetArrayLength());
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void BspInfo_Prints_Source_Text_Report_With_Warnings()
	{
		byte[] bytes = BuildSourceBsp(20, compressedVisibility: true);
		string path = WriteTempBsp(bytes);
		try
		{
			(int code, string stdout, string stderr) = RunBspInfo(path, "--no-map");
			Assert.Equal(0, code);
			Assert.Equal("", stderr);
			Assert.Contains("BSP: " + Path.GetFileName(path), stdout);
			Assert.Contains("format     Source VBSP", stdout);
			Assert.Contains("version    20 (Source VBSP 20)", stdout);
			Assert.Contains("Geometry:", stdout);
			Assert.Contains("Warnings:", stdout);
			Assert.Contains("Visibility lump is compressed", stdout);
			Assert.Contains("DEV/DEV_MEASUREGENERIC01", stdout);
			Assert.Contains("info_player_start", stdout);
			Assert.Contains("Entities: 2", stdout);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void BspInfo_Rejects_Source_Version_21_With_Clear_Diagnostic()
	{
		byte[] bytes = BuildSourceBsp(21);
		string path = WriteTempBsp(bytes);
		try
		{
			(int code, string stdout, string stderr) = RunBspInfo(path, "--json");
			Assert.Equal(2, code);
			Assert.Equal("", stdout);
			Assert.Contains("Unsupported Source BSP version 21", stderr);
			Assert.Contains("19 and 20", stderr);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void BspInfo_Handles_Truncated_Source_Bsp_Without_Throwing()
	{
		byte[] bytes = BuildSourceBsp(20);
		byte[] truncated = bytes[..(bytes.Length / 2)];
		string path = WriteTempBsp(truncated);
		try
		{
			(int code, string stdout, string stderr) = RunBspInfo(path, "--json");
			Assert.Equal(2, code);
			Assert.Equal("", stdout);
			Assert.StartsWith("error:", stderr);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void BspInfo_Prints_GoldSrc_Text_Report_As_Before()
	{
		byte[] bytes = BuildGoldSrcBsp();
		string path = WriteTempBsp(bytes);
		try
		{
			(int code, string stdout, string stderr) = RunBspInfo(path);
			Assert.Equal(0, code);
			Assert.Equal("", stderr);
			Assert.Contains("version    30 (GoldSrc BSP30)", stdout);
			Assert.Contains("Lump directory:", stdout);
			Assert.Contains("Limits (modern GoldSrc compiler chart", stdout);
			Assert.Contains("Entities: 1", stdout);
			Assert.Contains("worldspawn", stdout);
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void BspInfo_Reads_GoldSrc_Json_With_Existing_Fields()
	{
		byte[] bytes = BuildGoldSrcBsp();
		string path = WriteTempBsp(bytes);
		try
		{
			(int code, string stdout, string stderr) = RunBspInfo(path, "--json");
			Assert.Equal(0, code);
			Assert.Equal("", stderr);
			using JsonDocument doc = JsonDocument.Parse(stdout);
			JsonElement root = doc.RootElement;
			Assert.Equal(30, root.GetProperty("version").GetInt32());
			Assert.Equal("GoldSrc BSP30", root.GetProperty("versionName").GetString());
			Assert.Equal(1, root.GetProperty("entities").GetInt32());
			Assert.Equal(0, root.GetProperty("textureStats").GetArrayLength());
			Assert.Equal(12, root.GetProperty("limits").GetArrayLength());
		}
		finally
		{
			File.Delete(path);
		}
	}

	[Fact]
	public void BspInfo_Rejects_Unsupported_GoldSrc_Header_Version()
	{
		byte[] bytes = BuildGoldSrcBsp();
		BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0), 29);
		string path = WriteTempBsp(bytes);
		try
		{
			(int code, string stdout, string stderr) = RunBspInfo(path, "--json");
			Assert.Equal(2, code);
			Assert.Equal("", stdout);
			Assert.Contains("Unsupported BSP version 29", stderr);
		}
		finally
		{
			File.Delete(path);
		}
	}

	private static (int Code, string StdOut, string StdErr) RunBspInfo(string path, params string[] extraArgs)
	{
		string[] args = [path, .. extraArgs];
		using var stdout = new StringWriter();
		using var stderr = new StringWriter();
		int code = BspInfoProgram.Run(args, stdout, stderr);
		return (code, stdout.ToString(), stderr.ToString());
	}

	private static string WriteTempBsp(byte[] bytes)
	{
		string path = Path.Combine(Path.GetTempPath(), $"osm2valvemaps-bspinfo-{Guid.NewGuid():N}.bsp");
		File.WriteAllBytes(path, bytes);
		return path;
	}

	private static byte[] BuildGoldSrcBsp()
	{
		byte[][] lumps = new byte[15][];
		for (int i = 0; i < lumps.Length; i++)
			lumps[i] = [];
		lumps[0] = Encoding.ASCII.GetBytes("{\n\"classname\" \"worldspawn\"\n}\0");
		lumps[3] = new byte[12];
		return AssembleGoldSrc(lumps);
	}

	private static byte[] AssembleGoldSrc(byte[][] lumps)
	{
		int offset = 4 + 15 * 8;
		int total = offset + lumps.Sum(lump => lump.Length);
		byte[] result = new byte[total];
		BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(0), 30);
		for (int i = 0; i < 15; i++)
		{
			int entry = 4 + i * 8;
			BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(entry), offset);
			BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(entry + 4), lumps[i].Length);
			lumps[i].CopyTo(result.AsSpan(offset));
			offset += lumps[i].Length;
		}
		return result;
	}

	private static byte[] BuildSourceBsp(int version, bool compressedVisibility = false)
	{
		byte[][] lumps = new byte[SourceBspFile.LumpCount][];
		for (int i = 0; i < lumps.Length; i++)
			lumps[i] = [];

		lumps[SourceBspFile.LumpEntities] = Encoding.ASCII.GetBytes(
			"{\n\"classname\" \"worldspawn\"\n\"mapversion\" \"1\"\n}\0" +
			"{\n\"classname\" \"info_player_start\"\n\"origin\" \"32 64 16\"\n}\0");

		byte[] plane = new byte[SourceBspFile.PlaneSize];
		BinaryPrimitives.WriteSingleLittleEndian(plane.AsSpan(8), 1f);
		BinaryPrimitives.WriteInt32LittleEndian(plane.AsSpan(16), 2);
		lumps[SourceBspFile.LumpPlanes] = plane;

		byte[] texData = new byte[SourceBspFile.TexDataSize];
		BinaryPrimitives.WriteInt32LittleEndian(texData.AsSpan(12), 0);
		BinaryPrimitives.WriteInt32LittleEndian(texData.AsSpan(16), 64);
		BinaryPrimitives.WriteInt32LittleEndian(texData.AsSpan(20), 32);
		BinaryPrimitives.WriteInt32LittleEndian(texData.AsSpan(24), 64);
		BinaryPrimitives.WriteInt32LittleEndian(texData.AsSpan(28), 32);
		lumps[SourceBspFile.LumpTexData] = texData;

		float[] vertices = [0, 0, 0, 64, 0, 0, 0, 128, 0];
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
		face[16] = 0;
		face[17] = 255;
		face[18] = 255;
		face[19] = 255;
		BinaryPrimitives.WriteInt32LittleEndian(face.AsSpan(20), -1);
		lumps[SourceBspFile.LumpFaces] = face;

		lumps[SourceBspFile.LumpLighting] = [1, 2, 3, 4, 5, 6];

		byte[] leaf = new byte[SourceBspFile.LeafSize];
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
		BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(0), 0f);
		BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(4), 0f);
		BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(8), 0f);
		BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(12), 64f);
		BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(16), 128f);
		BinaryPrimitives.WriteSingleLittleEndian(model.AsSpan(20), 64f);
		BinaryPrimitives.WriteInt32LittleEndian(model.AsSpan(36), 0);
		BinaryPrimitives.WriteInt32LittleEndian(model.AsSpan(40), 0);
		BinaryPrimitives.WriteInt32LittleEndian(model.AsSpan(44), 1);
		lumps[SourceBspFile.LumpModels] = model;

		lumps[SourceBspFile.LumpTexDataStringData] = Encoding.ASCII.GetBytes("DEV/DEV_MEASUREGENERIC01\0");
		byte[] stringTable = new byte[4];
		BinaryPrimitives.WriteInt32LittleEndian(stringTable.AsSpan(0), 0);
		lumps[SourceBspFile.LumpTexDataStringTable] = stringTable;

		byte[] result = AssembleSource(version, lumps);
		if (compressedVisibility)
		{
			int entry = 8 + SourceBspFile.LumpVisibility * SourceBspFile.LumpEntrySize;
			BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(entry + 12), 100);
		}
		return result;
	}

	private static byte[] AssembleSource(int version, byte[][] lumps)
	{
		int offset = SourceBspFile.HeaderBytes;
		int total = offset + lumps.Sum(lump => lump.Length);
		byte[] result = new byte[total];
		result[0] = (byte)'V';
		result[1] = (byte)'B';
		result[2] = (byte)'S';
		result[3] = (byte)'P';
		BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(4), version);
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
