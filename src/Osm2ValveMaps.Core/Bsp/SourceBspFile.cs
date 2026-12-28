using System.Text;

namespace Osm2ValveMaps.Core;

public readonly record struct SourceBspTexData(int NameIndex, int Width, int Height, int ViewWidth, int ViewHeight);

public sealed record SourceBspTexture(string Name, int Width, int Height, int TexDataIndex);

public readonly record struct SourceBspPlane(Vec3 Normal, float Dist, int Type);

public readonly record struct SourceBspTexInfo(
	Vec3 NormalS, float DistS, Vec3 NormalT, float DistT,
	Vec3 LightmapNormalS, float LightmapDistS, Vec3 LightmapNormalT, float LightmapDistT,
	int Flags, int TexDataIndex);

public readonly record struct SourceBspFace(
	int PlaneIndex, int Side, int OnNode, int FirstEdge, int EdgeCount, int TexInfoIndex,
	int DisplacementInfo, int SurfaceFogVolumeId, uint Styles, int LightOffset, float Area,
	int LightmapMinsX, int LightmapMinsY, int LightmapSizeX, int LightmapSizeY,
	int OriginalFace, int FirstPrimitive, int PrimitiveCount, bool DisableDynamicShadows, uint SmoothingGroups)
{
	/// <summary>Number of light styles before the first unused (255) slot in styles[4].</summary>
	public int ActiveStyleCount
	{
		get
		{
			int count = 0;
			for (int i = 0; i < 4; i++)
			{
				if (((Styles >> (i * 8)) & 0xFF) == 0xFF)
					break;
				count++;
			}
			return count;
		}
	}
}

public readonly record struct SourceBspNode(
	int PlaneIndex, int Child0, int Child1,
	short MinX, short MinY, short MinZ, short MaxX, short MaxY, short MaxZ,
	int FirstFace, int FaceCount, short Area);

public readonly record struct SourceBspLeaf(
	int Contents, short Cluster, short Area,
	short MinX, short MinY, short MinZ, short MaxX, short MaxY, short MaxZ,
	int FirstLeafFace, int LeafFaceCount, int FirstLeafBrush, int LeafBrushCount,
	short WaterDataId);

public readonly record struct SourceBspModel(
	float MinX, float MinY, float MinZ, float MaxX, float MaxY, float MaxZ,
	Vec3 Origin, int HeadNode, int FirstFace, int FaceCount);

/// <summary>
/// Reader for Source-engine BSP files (VBSP versions 19 and 20). This is a
/// separate format from GoldSrc BSP30; it uses a 64-lump directory and Source
/// record layouts. Only the lumps needed for entity, texture, face geometry and
/// world-bounds inspection are decoded.
/// </summary>
public sealed class SourceBspFile
{
	public const int Version19 = 19;
	public const int Version20 = 20;
	public const int LumpCount = 64;
	public const int LumpEntrySize = 16;
	public const int HeaderBytes = 8 + LumpCount * LumpEntrySize + 4;

	public const int LumpEntities = 0;
	public const int LumpPlanes = 1;
	public const int LumpTexData = 2;
	public const int LumpVertices = 3;
	public const int LumpVisibility = 4;
	public const int LumpNodes = 5;
	public const int LumpTexInfo = 6;
	public const int LumpFaces = 7;
	public const int LumpLighting = 8;
	public const int LumpLeaves = 10;
	public const int LumpEdges = 12;
	public const int LumpSurfEdges = 13;
	public const int LumpModels = 14;
	public const int LumpLeafFaces = 16;
	public const int LumpLeafBrushes = 17;
	public const int LumpGameLump = 35;
	public const int LumpTexDataStringData = 43;
	public const int LumpTexDataStringTable = 44;

	public const int PlaneSize = 20;
	public const int VertexSize = 12;
	public const int NodeSize = 32;
	public const int TexInfoSize = 72;
	public const int FaceSize = 56;
	public const int LeafSize = 56;
	public const int EdgeSize = 4;
	public const int ModelSize = 48;
	public const int TexDataSize = 32;

	public int Version { get; private init; }
	public long FileBytes { get; private init; }
	public IReadOnlyList<(int Offset, int Length, int Version, int UncompressedSize)> Lumps { get; private init; } = [];
	public IReadOnlyList<BspEntity> Entities { get; private init; } = [];
	public IReadOnlyList<SourceBspPlane> Planes { get; private init; } = [];
	public IReadOnlyList<Vec3> Vertices { get; private init; } = [];
	public IReadOnlyList<SourceBspNode> Nodes { get; private init; } = [];
	public IReadOnlyList<SourceBspTexInfo> TexInfos { get; private init; } = [];
	public IReadOnlyList<SourceBspFace> Faces { get; private init; } = [];
	public IReadOnlyList<SourceBspLeaf> Leaves { get; private init; } = [];
	public IReadOnlyList<BspEdge> Edges { get; private init; } = [];
	public IReadOnlyList<int> SurfEdges { get; private init; } = [];
	public IReadOnlyList<SourceBspModel> Models { get; private init; } = [];
	public IReadOnlyList<SourceBspTexData> TexDatas { get; private init; } = [];
	public IReadOnlyList<string> TexDataStrings { get; private init; } = [];
	public IReadOnlyList<SourceBspTexture> Textures { get; private init; } = [];
	public int VisibilityBytes { get; private init; }
	public int LightingBytes { get; private init; }
	public bool VisibilityCompressed { get; private init; }
	public bool LightingCompressed { get; private init; }
	public int GameLumpBytes { get; private init; }
	public bool GameLumpCompressed { get; private init; }

	public static SourceBspFile Load(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		return Read(File.ReadAllBytes(path));
	}

	public static SourceBspFile Read(byte[] data)
	{
		ArgumentNullException.ThrowIfNull(data);
		if (data.Length < 4)
			throw new InvalidDataException("The file is too short to contain a BSP header.");
		if (data[0] != (byte)'V' || data[1] != (byte)'B' || data[2] != (byte)'S' || data[3] != (byte)'P')
			throw new InvalidDataException("The file does not start with the VBSP identifier; this reader supports Source VBSP files only.");
		if (data.Length < 8)
			throw new InvalidDataException("The file is too short to contain a VBSP version.");
		int version = BitConverter.ToInt32(data, 4);
		if (version != Version19 && version != Version20)
		{
			string kind = version switch
			{
				21 => "Source-engine BSP version 21 (unsupported)",
				_ => "unknown BSP",
			};
			throw new InvalidDataException($"Unsupported Source BSP version {version} ({kind}); this reader supports Source VBSP versions 19 and 20.");
		}
		if (data.Length < HeaderBytes)
			throw new InvalidDataException("The file is too short to contain the 1036-byte VBSP header and 64-lump directory.");

		(int Offset, int Length, int Version, int UncompressedSize)[] lumps = new (int, int, int, int)[LumpCount];
		for (int i = 0; i < LumpCount; i++)
		{
			int entry = 8 + i * LumpEntrySize;
			int offset = BitConverter.ToInt32(data, entry);
			int length = BitConverter.ToInt32(data, entry + 4);
			int lumpVersion = BitConverter.ToInt32(data, entry + 8);
			int uncompressedSize = BitConverter.ToInt32(data, entry + 12);
			if (offset < 0 || length < 0 || uncompressedSize < 0 || (long)offset + length > data.Length)
				throw new InvalidDataException($"Source BSP lump {i} lies outside the file (offset {offset}, length {length}, file {data.Length} bytes).");
			lumps[i] = (offset, length, lumpVersion, uncompressedSize);
		}

		ValidateLumpLengths(lumps);
		ValidateCompressedLumps(lumps);

		string entityText = Encoding.ASCII.GetString(data, lumps[LumpEntities].Offset, lumps[LumpEntities].Length);
		List<BspEntity> entities = BspFile.ParseEntities(entityText);

		List<SourceBspPlane> planes = [];
		for (int offset = 0; offset + PlaneSize <= lumps[LumpPlanes].Length; offset += PlaneSize)
		{
			int b = lumps[LumpPlanes].Offset + offset;
			planes.Add(new SourceBspPlane(
				new Vec3(BitConverter.ToSingle(data, b), BitConverter.ToSingle(data, b + 4), BitConverter.ToSingle(data, b + 8)),
				BitConverter.ToSingle(data, b + 12),
				BitConverter.ToInt32(data, b + 16)));
		}

		List<Vec3> vertices = [];
		for (int offset = 0; offset + VertexSize <= lumps[LumpVertices].Length; offset += VertexSize)
		{
			int b = lumps[LumpVertices].Offset + offset;
			vertices.Add(new Vec3(BitConverter.ToSingle(data, b), BitConverter.ToSingle(data, b + 4), BitConverter.ToSingle(data, b + 8)));
		}

		List<SourceBspNode> nodes = [];
		for (int offset = 0; offset + NodeSize <= lumps[LumpNodes].Length; offset += NodeSize)
		{
			int b = lumps[LumpNodes].Offset + offset;
			nodes.Add(new SourceBspNode(
				BitConverter.ToInt32(data, b),
				BitConverter.ToInt32(data, b + 4),
				BitConverter.ToInt32(data, b + 8),
				BitConverter.ToInt16(data, b + 12),
				BitConverter.ToInt16(data, b + 14),
				BitConverter.ToInt16(data, b + 16),
				BitConverter.ToInt16(data, b + 18),
				BitConverter.ToInt16(data, b + 20),
				BitConverter.ToInt16(data, b + 22),
				BitConverter.ToUInt16(data, b + 24),
				BitConverter.ToUInt16(data, b + 26),
				BitConverter.ToInt16(data, b + 28)));
		}

		List<SourceBspTexInfo> texInfos = [];
		for (int offset = 0; offset + TexInfoSize <= lumps[LumpTexInfo].Length; offset += TexInfoSize)
		{
			int b = lumps[LumpTexInfo].Offset + offset;
			texInfos.Add(new SourceBspTexInfo(
				new Vec3(BitConverter.ToSingle(data, b), BitConverter.ToSingle(data, b + 4), BitConverter.ToSingle(data, b + 8)),
				BitConverter.ToSingle(data, b + 12),
				new Vec3(BitConverter.ToSingle(data, b + 16), BitConverter.ToSingle(data, b + 20), BitConverter.ToSingle(data, b + 24)),
				BitConverter.ToSingle(data, b + 28),
				new Vec3(BitConverter.ToSingle(data, b + 32), BitConverter.ToSingle(data, b + 36), BitConverter.ToSingle(data, b + 40)),
				BitConverter.ToSingle(data, b + 44),
				new Vec3(BitConverter.ToSingle(data, b + 48), BitConverter.ToSingle(data, b + 52), BitConverter.ToSingle(data, b + 56)),
				BitConverter.ToSingle(data, b + 60),
				BitConverter.ToInt32(data, b + 64),
				BitConverter.ToInt32(data, b + 68)));
		}

		List<SourceBspFace> faces = [];
		for (int offset = 0; offset + FaceSize <= lumps[LumpFaces].Length; offset += FaceSize)
		{
			int b = lumps[LumpFaces].Offset + offset;
			ushort rawPrimitives = BitConverter.ToUInt16(data, b + 48);
			faces.Add(new SourceBspFace(
				BitConverter.ToUInt16(data, b),
				data[b + 2],
				data[b + 3],
				BitConverter.ToInt32(data, b + 4),
				BitConverter.ToInt16(data, b + 8),
				BitConverter.ToInt16(data, b + 10),
				BitConverter.ToInt16(data, b + 12),
				BitConverter.ToInt16(data, b + 14),
				BitConverter.ToUInt32(data, b + 16),
				BitConverter.ToInt32(data, b + 20),
				BitConverter.ToSingle(data, b + 24),
				BitConverter.ToInt32(data, b + 28),
				BitConverter.ToInt32(data, b + 32),
				BitConverter.ToInt32(data, b + 36),
				BitConverter.ToInt32(data, b + 40),
				BitConverter.ToInt32(data, b + 44),
				BitConverter.ToUInt16(data, b + 50),
				rawPrimitives & 0x7FFF,
				(rawPrimitives & 0x8000) != 0,
				BitConverter.ToUInt32(data, b + 52)));
		}

		int leafVersion = lumps[LumpLeaves].Version;
		int leafSize = leafVersion == 1 ? 32 : LeafSize;
		List<SourceBspLeaf> leaves = [];
		for (int offset = 0; offset + leafSize <= lumps[LumpLeaves].Length; offset += leafSize)
		{
			int b = lumps[LumpLeaves].Offset + offset;
			leaves.Add(new SourceBspLeaf(
				BitConverter.ToInt32(data, b),
				BitConverter.ToInt16(data, b + 4),
				BitConverter.ToInt16(data, b + 6),
				BitConverter.ToInt16(data, b + 8),
				BitConverter.ToInt16(data, b + 10),
				BitConverter.ToInt16(data, b + 12),
				BitConverter.ToInt16(data, b + 14),
				BitConverter.ToInt16(data, b + 16),
				BitConverter.ToInt16(data, b + 18),
				BitConverter.ToUInt16(data, b + 20),
				BitConverter.ToUInt16(data, b + 22),
				BitConverter.ToUInt16(data, b + 24),
				BitConverter.ToUInt16(data, b + 26),
				BitConverter.ToInt16(data, b + 28)));
		}

		List<BspEdge> edges = [];
		for (int offset = 0; offset + EdgeSize <= lumps[LumpEdges].Length; offset += EdgeSize)
		{
			int b = lumps[LumpEdges].Offset + offset;
			edges.Add(new BspEdge(BitConverter.ToUInt16(data, b), BitConverter.ToUInt16(data, b + 2)));
		}

		List<int> surfEdges = [];
		for (int offset = 0; offset + 4 <= lumps[LumpSurfEdges].Length; offset += 4)
			surfEdges.Add(BitConverter.ToInt32(data, lumps[LumpSurfEdges].Offset + offset));

		List<SourceBspModel> models = [];
		for (int offset = 0; offset + ModelSize <= lumps[LumpModels].Length; offset += ModelSize)
		{
			int b = lumps[LumpModels].Offset + offset;
			models.Add(new SourceBspModel(
				BitConverter.ToSingle(data, b),
				BitConverter.ToSingle(data, b + 4),
				BitConverter.ToSingle(data, b + 8),
				BitConverter.ToSingle(data, b + 12),
				BitConverter.ToSingle(data, b + 16),
				BitConverter.ToSingle(data, b + 20),
				new Vec3(BitConverter.ToSingle(data, b + 24), BitConverter.ToSingle(data, b + 28), BitConverter.ToSingle(data, b + 32)),
				BitConverter.ToInt32(data, b + 36),
				BitConverter.ToInt32(data, b + 40),
				BitConverter.ToInt32(data, b + 44)));
		}

		List<SourceBspTexData> texDatas = [];
		for (int offset = 0; offset + TexDataSize <= lumps[LumpTexData].Length; offset += TexDataSize)
		{
			int b = lumps[LumpTexData].Offset + offset;
			texDatas.Add(new SourceBspTexData(
				BitConverter.ToInt32(data, b + 12),
				BitConverter.ToInt32(data, b + 16),
				BitConverter.ToInt32(data, b + 20),
				BitConverter.ToInt32(data, b + 24),
				BitConverter.ToInt32(data, b + 28)));
		}

		(List<string> texDataStrings, List<string>? textureNames) = ReadTexDataStrings(data, lumps);
		List<SourceBspTexture> textures = [];
		for (int i = 0; i < texDatas.Count; i++)
		{
			SourceBspTexData texData = texDatas[i];
			if (texData.NameIndex < 0 || texData.NameIndex >= textureNames!.Count)
				throw new InvalidDataException($"Source BSP texdata {i} references string table index {texData.NameIndex}, but the table has {textureNames!.Count} entries.");
			textures.Add(new SourceBspTexture(textureNames[texData.NameIndex], texData.Width, texData.Height, i));
		}

		ValidateCrossReferences(lumps, planes, vertices, nodes, texInfos, faces, leaves, edges, surfEdges, models, texDatas);

		return new SourceBspFile
		{
			Version = version,
			FileBytes = data.Length,
			Lumps = lumps,
			Entities = entities,
			Planes = planes,
			Vertices = vertices,
			Nodes = nodes,
			TexInfos = texInfos,
			Faces = faces,
			Leaves = leaves,
			Edges = edges,
			SurfEdges = surfEdges,
			Models = models,
			TexDatas = texDatas,
			TexDataStrings = texDataStrings,
			Textures = textures,
			VisibilityBytes = lumps[LumpVisibility].Length,
			LightingBytes = lumps[LumpLighting].Length,
			VisibilityCompressed = lumps[LumpVisibility].UncompressedSize != 0,
			LightingCompressed = lumps[LumpLighting].UncompressedSize != 0,
			GameLumpBytes = lumps[LumpGameLump].Length,
			GameLumpCompressed = lumps[LumpGameLump].UncompressedSize != 0,
		};
	}

	private static void ValidateCrossReferences(
		(int Offset, int Length, int Version, int UncompressedSize)[] lumps,
		List<SourceBspPlane> planes,
		List<Vec3> vertices,
		List<SourceBspNode> nodes,
		List<SourceBspTexInfo> texInfos,
		List<SourceBspFace> faces,
		List<SourceBspLeaf> leaves,
		List<BspEdge> edges,
		List<int> surfEdges,
		List<SourceBspModel> models,
		List<SourceBspTexData> texDatas)
	{
		for (int i = 0; i < texInfos.Count; i++)
		{
			int texDataIndex = texInfos[i].TexDataIndex;
			if (texDataIndex < 0 || texDataIndex >= texDatas.Count)
				throw new InvalidDataException($"Source BSP texinfo {i} references texdata {texDataIndex}, but there are {texDatas.Count} texdata records.");
		}

		for (int i = 0; i < edges.Count; i++)
		{
			BspEdge edge = edges[i];
			if (edge.V0 < 0 || edge.V0 >= vertices.Count || edge.V1 < 0 || edge.V1 >= vertices.Count)
				throw new InvalidDataException($"Source BSP edge {i} references vertex {edge.V0}..{edge.V1}, but there are {vertices.Count} vertices.");
		}

		for (int i = 0; i < faces.Count; i++)
		{
			SourceBspFace face = faces[i];
			if (face.PlaneIndex < 0 || face.PlaneIndex >= planes.Count)
				throw new InvalidDataException($"Source BSP face {i} references plane {face.PlaneIndex}, but there are {planes.Count} planes.");
			if (face.TexInfoIndex < 0 || face.TexInfoIndex >= texInfos.Count)
				throw new InvalidDataException($"Source BSP face {i} references texinfo {face.TexInfoIndex}, but there are {texInfos.Count} texinfo records.");
			if (face.EdgeCount < 3 || face.FirstEdge < 0 || (long)face.FirstEdge + face.EdgeCount > surfEdges.Count)
				throw new InvalidDataException($"Source BSP face {i} has an invalid edge range (first {face.FirstEdge}, count {face.EdgeCount}, surfedges {surfEdges.Count}).");
			for (int e = 0; e < face.EdgeCount; e++)
			{
				int surfEdgeIndex = face.FirstEdge + e;
				int signedEdge = surfEdges[surfEdgeIndex];
				if (signedEdge == 0 || signedEdge == int.MinValue)
					throw new InvalidDataException($"Source BSP face {i} references invalid surfedge {signedEdge} at index {surfEdgeIndex}.");
				long edgeIndex = signedEdge > 0 ? signedEdge : -(long)signedEdge;
				if (edgeIndex <= 0 || edgeIndex >= edges.Count)
					throw new InvalidDataException($"Source BSP face {i} surfedge {surfEdgeIndex} references edge {edgeIndex}, but there are {edges.Count} edges.");
			}
		}

		for (int i = 0; i < nodes.Count; i++)
		{
			SourceBspNode node = nodes[i];
			if (node.PlaneIndex < 0 || node.PlaneIndex >= planes.Count)
				throw new InvalidDataException($"Source BSP node {i} references plane {node.PlaneIndex}, but there are {planes.Count} planes.");
			ValidateChild(node.Child0, nodes.Count, leaves.Count, i, 0);
			ValidateChild(node.Child1, nodes.Count, leaves.Count, i, 1);
			if (node.FirstFace < 0 || node.FaceCount < 0 || (long)node.FirstFace + node.FaceCount > faces.Count)
				throw new InvalidDataException($"Source BSP node {i} has an invalid face range (first {node.FirstFace}, count {node.FaceCount}, faces {faces.Count}).");
		}

		int leafFaceEntries = lumps[LumpLeafFaces].Length / 2;
		int leafBrushEntries = lumps[LumpLeafBrushes].Length / 2;
		for (int i = 0; i < leaves.Count; i++)
		{
			SourceBspLeaf leaf = leaves[i];
			if (leaf.FirstLeafFace < 0 || leaf.LeafFaceCount < 0 || (long)leaf.FirstLeafFace + leaf.LeafFaceCount > leafFaceEntries)
				throw new InvalidDataException($"Source BSP leaf {i} has an invalid leafface range (first {leaf.FirstLeafFace}, count {leaf.LeafFaceCount}, entries {leafFaceEntries}).");
			if (leaf.FirstLeafBrush < 0 || leaf.LeafBrushCount < 0 || (long)leaf.FirstLeafBrush + leaf.LeafBrushCount > leafBrushEntries)
				throw new InvalidDataException($"Source BSP leaf {i} has an invalid leafbrush range (first {leaf.FirstLeafBrush}, count {leaf.LeafBrushCount}, entries {leafBrushEntries}).");
		}

		for (int i = 0; i < models.Count; i++)
		{
			SourceBspModel model = models[i];
			if (model.HeadNode < -1 || model.HeadNode >= nodes.Count)
				throw new InvalidDataException($"Source BSP model {i} references head node {model.HeadNode}, but there are {nodes.Count} nodes.");
			if (model.FirstFace < 0 || model.FaceCount < 0 || (long)model.FirstFace + model.FaceCount > faces.Count)
				throw new InvalidDataException($"Source BSP model {i} has an invalid face range (first {model.FirstFace}, count {model.FaceCount}, faces {faces.Count}).");
		}
	}

	private static void ValidateChild(int child, int nodeCount, int leafCount, int nodeIndex, int side)
	{
		if (child >= 0)
		{
			if (child >= nodeCount)
				throw new InvalidDataException($"Source BSP node {nodeIndex} child {side} references node {child}, but there are {nodeCount} nodes.");
			return;
		}
		long leafIndex = -(long)child - 1;
		if (leafIndex < 0 || leafIndex >= leafCount)
			throw new InvalidDataException($"Source BSP node {nodeIndex} child {side} references leaf {leafIndex}, but there are {leafCount} leaves.");
	}

	private static void ValidateLumpLengths((int Offset, int Length, int Version, int UncompressedSize)[] lumps)
	{
		int leafVersion = lumps[LumpLeaves].Version;
		if (leafVersion != 0 && leafVersion != 1)
			throw new InvalidDataException($"Source BSP leaves lump has unsupported version {leafVersion}; only version 0 (56-byte) and version 1 (32-byte) leaves are supported.");
		int leafRecordSize = leafVersion == 1 ? 32 : LeafSize;
		(int Lump, int RecordSize, string Name)[] fixedLumps =
		[
			(LumpPlanes, PlaneSize, "planes"),
			(LumpTexData, TexDataSize, "texdata"),
			(LumpVertices, VertexSize, "vertices"),
			(LumpNodes, NodeSize, "nodes"),
			(LumpTexInfo, TexInfoSize, "texinfo"),
			(LumpFaces, FaceSize, "faces"),
			(LumpLeaves, leafRecordSize, "leaves"),
			(LumpEdges, EdgeSize, "edges"),
			(LumpSurfEdges, 4, "surfedges"),
			(LumpModels, ModelSize, "models"),
			(LumpTexDataStringTable, 4, "texdata string table"),
		];
		foreach ((int lump, int recordSize, string name) in fixedLumps)
		{
			int length = lumps[lump].Length;
			if (length % recordSize != 0)
				throw new InvalidDataException($"Source BSP {name} lump length {length} is not a multiple of its {recordSize}-byte record size.");
		}
	}

	private static void ValidateCompressedLumps((int Offset, int Length, int Version, int UncompressedSize)[] lumps)
	{
		int[] parsedLumps =
		[
			LumpEntities, LumpPlanes, LumpTexData, LumpVertices, LumpNodes, LumpTexInfo,
			LumpFaces, LumpLeaves, LumpEdges, LumpSurfEdges, LumpModels,
			LumpTexDataStringData, LumpTexDataStringTable,
		];
		foreach (int lump in parsedLumps)
		{
			if (lumps[lump].UncompressedSize != 0)
				throw new InvalidDataException($"Source BSP lump {lump} is compressed (uncompressed size {lumps[lump].UncompressedSize}); compressed Source lumps are not supported.");
		}
	}

	private static (List<string> Strings, List<string>? Names) ReadTexDataStrings(byte[] data, (int Offset, int Length, int Version, int UncompressedSize)[] lumps)
	{
		var strings = new List<string>();
		if (lumps[LumpTexDataStringData].Length == 0)
			return (strings, strings);
		byte[] rawData = data.AsSpan(lumps[LumpTexDataStringData].Offset, lumps[LumpTexDataStringData].Length).ToArray();
		if (lumps[LumpTexDataStringTable].Length == 0)
			return (strings, strings);

		int count = lumps[LumpTexDataStringTable].Length / 4;
		int tableOffset = lumps[LumpTexDataStringTable].Offset;
		for (int i = 0; i < count; i++)
		{
			int stringOffset = BitConverter.ToInt32(data, tableOffset + i * 4);
			if (stringOffset < 0 || stringOffset >= rawData.Length)
				throw new InvalidDataException($"Source BSP texdata string table entry {i} points to offset {stringOffset}, outside the {rawData.Length}-byte string data lump.");
			int end = Array.IndexOf(rawData, (byte)0, stringOffset);
			if (end < 0)
				throw new InvalidDataException($"Source BSP texdata string at offset {stringOffset} is not NUL-terminated.");
			strings.Add(Encoding.ASCII.GetString(rawData, stringOffset, end - stringOffset));
		}
		return (strings, strings);
	}

	public IReadOnlyList<Vec3> GetFaceVertices(int faceIndex)
	{
		if (faceIndex < 0 || faceIndex >= Faces.Count)
			throw new ArgumentOutOfRangeException(nameof(faceIndex));
		SourceBspFace face = Faces[faceIndex];
		if (face.EdgeCount < 3 || face.FirstEdge < 0)
			throw new InvalidDataException($"Source BSP face {faceIndex} has an invalid edge range (first {face.FirstEdge}, count {face.EdgeCount}).");
		List<Vec3> result = new(face.EdgeCount);
		for (int i = 0; i < face.EdgeCount; i++)
		{
			int index = face.FirstEdge + i;
			if (index < 0 || index >= SurfEdges.Count)
				throw new InvalidDataException($"Source BSP face {faceIndex} references surfedge index {index}, but the surfedge lump has {SurfEdges.Count} entries.");
			int signedEdge = SurfEdges[index];
			if (signedEdge == 0 || signedEdge == int.MinValue)
				throw new InvalidDataException($"Source BSP face {faceIndex} references invalid surfedge {signedEdge} at index {index}.");
			long edgeIndex = signedEdge > 0 ? signedEdge : -(long)signedEdge;
			if (edgeIndex <= 0 || edgeIndex >= Edges.Count)
				throw new InvalidDataException($"Source BSP face {faceIndex} surfedge {index} references edge {edgeIndex}, but there are {Edges.Count} edges.");
			BspEdge edge = Edges[(int)edgeIndex];
			int vertexIndex = signedEdge > 0 ? edge.V0 : edge.V1;
			if (vertexIndex < 0 || vertexIndex >= Vertices.Count)
				throw new InvalidDataException($"Source BSP face {faceIndex} edge {edgeIndex} references vertex {vertexIndex}, but there are {Vertices.Count} vertices.");
			result.Add(Vertices[vertexIndex]);
		}
		return result;
	}

	public string GetFaceTextureName(int faceIndex)
	{
		if (faceIndex < 0 || faceIndex >= Faces.Count)
			return "";
		SourceBspFace face = Faces[faceIndex];
		if (face.TexInfoIndex < 0 || face.TexInfoIndex >= TexInfos.Count)
			return "";
		int texDataIndex = TexInfos[face.TexInfoIndex].TexDataIndex;
		if (texDataIndex < 0 || texDataIndex >= Textures.Count)
			return "";
		return Textures[texDataIndex].Name;
	}

	public (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ) GetWorldBounds()
	{
		if (Models.Count > 0)
		{
			SourceBspModel world = Models[0];
			return (world.MinX, world.MinY, world.MinZ, world.MaxX, world.MaxY, world.MaxZ);
		}
		if (Vertices.Count == 0)
			return (0, 0, 0, 0, 0, 0);
		double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue;
		double maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
		foreach (Vec3 v in Vertices)
		{
			minX = Math.Min(minX, v.X); maxX = Math.Max(maxX, v.X);
			minY = Math.Min(minY, v.Y); maxY = Math.Max(maxY, v.Y);
			minZ = Math.Min(minZ, v.Z); maxZ = Math.Max(maxZ, v.Z);
		}
		return (minX, minY, minZ, maxX, maxY, maxZ);
	}
}
