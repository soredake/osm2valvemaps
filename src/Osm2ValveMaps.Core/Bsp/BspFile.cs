using System.Globalization;
using System.Text;

namespace Osm2ValveMaps.Core;

/// <summary>One key/value entity block parsed from the BSP entity lump.</summary>
public sealed record BspEntity(string ClassName, IReadOnlyDictionary<string, string> KeyValues)
{
	/// <summary>The <c>origin</c> key as a map-space point, or null when the entity has none.</summary>
	public Vec3? Origin
	{
		get
		{
			if (!KeyValues.TryGetValue("origin", out string? text))
				return null;
			string[] parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
			if (parts.Length != 3)
				return null;
			if (double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double x)
				&& double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double y)
				&& double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double z))
				return new Vec3(x, y, z);
			return null;
		}
	}
}

public readonly record struct BspPlane(Vec3 Normal, float Dist, int Type);

public sealed record BspTexture(string Name, int Width, int Height, long DataBytes)
{
	/// <summary>True when the miptex slot is empty (the BSP directory entry is -1).</summary>
	public bool IsEmpty => Name.Length == 0 && Width == 0 && Height == 0;
}

public readonly record struct BspTexInfo(Vec3 NormalS, float DistS, Vec3 NormalT, float DistT, int TextureIndex, int Flags);

public readonly record struct BspFace(int PlaneIndex, int Side, int FirstEdge, int EdgeCount, int TexInfoIndex, int LightOffset, int Styles);

public readonly record struct BspNode(int PlaneIndex, int Child0, int Child1, short MinX, short MinY, short MinZ, short MaxX, short MaxY, short MaxZ, int FirstFace, int FaceCount);

public readonly record struct BspLeaf(int Contents, int VisOffset, short MinX, short MinY, short MinZ, short MaxX, short MaxY, short MaxZ, int FirstMarkSurface, int MarkSurfaceCount);

public readonly record struct BspClipNode(int PlaneIndex, short Child0, short Child1);

public readonly record struct BspEdge(ushort V0, ushort V1);

public readonly record struct BspModel(float MinX, float MinY, float MinZ, float MaxX, float MaxY, float MaxZ, Vec3 Origin, int HeadNode0, int HeadNode1, int HeadNode2, int HeadNode3, int VisLeaves, int FirstFace, int FaceCount);

/// <summary>
/// Reader for the compiled GoldSrc BSP format (version 30, lump layout from
/// <c>utils/common/bspfile.h</c>). Source-engine BSP versions (19/20) use a
/// different header and lump set and are rejected with a clear error.
/// </summary>
public sealed class BspFile
{
	public const int GoldSrcVersion = 30;
	public const int LumpEntities = 0;
	public const int LumpPlanes = 1;
	public const int LumpTextures = 2;
	public const int LumpVertices = 3;
	public const int LumpVisibility = 4;
	public const int LumpNodes = 5;
	public const int LumpTexInfo = 6;
	public const int LumpFaces = 7;
	public const int LumpLighting = 8;
	public const int LumpClipNodes = 9;
	public const int LumpLeaves = 10;
	public const int LumpMarkSurfaces = 11;
	public const int LumpEdges = 12;
	public const int LumpSurfEdges = 13;
	public const int LumpModels = 14;
	public const int LumpCount = 15;

	/// <summary>Stock GoldSrc BSP record sizes in bytes.</summary>
	public const int PlaneSize = 20;
	public const int VertexSize = 12;
	public const int NodeSize = 24;
	public const int TexInfoSize = 40;
	public const int FaceSize = 20;
	public const int ClipNodeSize = 8;
	// GoldSrc dleaf_t: contents/visofs (8) + mins/maxs (12) + marksurface counts (4) + ambient (4).
	public const int LeafSize = 28;
	public const int EdgeSize = 4;
	public const int ModelSize = 64;

	public const int ContentsEmpty = -1;
	public const int ContentsSolid = -2;
	public const int ContentsWater = -3;
	public const int ContentsSlime = -4;
	public const int ContentsLava = -5;
	public const int ContentsSky = -6;

	/// <summary>Modern compiler chart limits for GoldSrc, from docs/ENGINE_LIMITS.md.</summary>
	public static readonly IReadOnlyDictionary<string, int> GoldSrcLimits = new Dictionary<string, int>
	{
		["models"] = 512,
		["planes"] = 32768,
		["textures"] = 512,
		["vertices"] = 65535,
		["nodes"] = 32767,
		["texinfo"] = 32768,
		["faces"] = 65535,
		["clipnodes"] = 32767,
		["leaves"] = 32760,
		["marksurfaces"] = 65535,
		["edges"] = 256000,
		["surfedges"] = 512000,
	};

	public int Version { get; private init; }
	public long FileBytes { get; private init; }
	public IReadOnlyList<(int Offset, int Length)> Lumps { get; private init; } = [];
	public IReadOnlyList<BspEntity> Entities { get; private init; } = [];
	public IReadOnlyList<BspPlane> Planes { get; private init; } = [];
	public IReadOnlyList<BspTexture> Textures { get; private init; } = [];
	public IReadOnlyList<Vec3> Vertices { get; private init; } = [];
	public IReadOnlyList<BspNode> Nodes { get; private init; } = [];
	public IReadOnlyList<BspTexInfo> TexInfos { get; private init; } = [];
	public IReadOnlyList<BspFace> Faces { get; private init; } = [];
	public IReadOnlyList<BspClipNode> ClipNodes { get; private init; } = [];
	public IReadOnlyList<BspLeaf> Leaves { get; private init; } = [];
	public IReadOnlyList<int> MarkSurfaces { get; private init; } = [];
	public IReadOnlyList<BspEdge> Edges { get; private init; } = [];
	public IReadOnlyList<int> SurfEdges { get; private init; } = [];
	public IReadOnlyList<BspModel> Models { get; private init; } = [];
	public int VisibilityBytes { get; private init; }
	public int LightingBytes { get; private init; }
	public long TextureDataBytes { get; private init; }

	public static BspFile Load(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		return Read(File.ReadAllBytes(path));
	}

	public static BspFile Read(byte[] data)
	{
		ArgumentNullException.ThrowIfNull(data);
		if (data.Length < 4)
			throw new InvalidDataException("The file is too short to contain a BSP header.");
		int version = BitConverter.ToInt32(data, 0);
		if (version != GoldSrcVersion)
		{
			string kind = version switch
			{
				19 or 20 => "Source-engine BSP",
				29 => "Quake/Half-Life beta BSP",
				_ => "unknown BSP",
			};
			throw new InvalidDataException($"Unsupported BSP version {version} ({kind}); this reader supports GoldSrc BSP version 30.");
		}
		if (data.Length < 4 + LumpCount * 8)
			throw new InvalidDataException("The file is too short to contain the GoldSrc BSP lump directory.");

		(int Offset, int Length)[] lumps = new (int, int)[LumpCount];
		for (int i = 0; i < LumpCount; i++)
		{
			int offset = BitConverter.ToInt32(data, 4 + i * 8);
			int length = BitConverter.ToInt32(data, 4 + i * 8 + 4);
			if (offset < 0 || length < 0 || (long)offset + length > data.Length)
				throw new InvalidDataException($"BSP lump {i} lies outside the file (offset {offset}, length {length}, file {data.Length} bytes).");
			lumps[i] = (offset, length);
		}

		ValidateLumpLengths(lumps);

		string entityText = Encoding.ASCII.GetString(data, lumps[LumpEntities].Offset, lumps[LumpEntities].Length);
		List<BspEntity> entities = ParseEntities(entityText);

		List<BspPlane> planes = [];
		for (int offset = 0; offset + PlaneSize <= lumps[LumpPlanes].Length; offset += PlaneSize)
		{
			int b = lumps[LumpPlanes].Offset + offset;
			planes.Add(new BspPlane(
				new Vec3(BitConverter.ToSingle(data, b), BitConverter.ToSingle(data, b + 4), BitConverter.ToSingle(data, b + 8)),
				BitConverter.ToSingle(data, b + 12),
				BitConverter.ToInt32(data, b + 16)));
		}

		(List<BspTexture> textures, long textureDataBytes) = ReadTextures(data, lumps[LumpTextures]);

		List<Vec3> vertices = [];
		for (int offset = 0; offset + VertexSize <= lumps[LumpVertices].Length; offset += VertexSize)
		{
			int b = lumps[LumpVertices].Offset + offset;
			vertices.Add(new Vec3(BitConverter.ToSingle(data, b), BitConverter.ToSingle(data, b + 4), BitConverter.ToSingle(data, b + 8)));
		}

		List<BspNode> nodes = [];
		for (int offset = 0; offset + NodeSize <= lumps[LumpNodes].Length; offset += NodeSize)
		{
			int b = lumps[LumpNodes].Offset + offset;
			nodes.Add(new BspNode(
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
				BitConverter.ToUInt16(data, b + 22)));
		}

		List<BspTexInfo> texInfos = [];
		for (int offset = 0; offset + TexInfoSize <= lumps[LumpTexInfo].Length; offset += TexInfoSize)
		{
			int b = lumps[LumpTexInfo].Offset + offset;
			texInfos.Add(new BspTexInfo(
				new Vec3(BitConverter.ToSingle(data, b), BitConverter.ToSingle(data, b + 4), BitConverter.ToSingle(data, b + 8)),
				BitConverter.ToSingle(data, b + 12),
				new Vec3(BitConverter.ToSingle(data, b + 16), BitConverter.ToSingle(data, b + 20), BitConverter.ToSingle(data, b + 24)),
				BitConverter.ToSingle(data, b + 28),
				BitConverter.ToInt32(data, b + 32),
				BitConverter.ToInt32(data, b + 36)));
		}

		List<BspFace> faces = [];
		for (int offset = 0; offset + FaceSize <= lumps[LumpFaces].Length; offset += FaceSize)
		{
			int b = lumps[LumpFaces].Offset + offset;
			faces.Add(new BspFace(
				BitConverter.ToInt16(data, b),
				BitConverter.ToInt16(data, b + 2),
				BitConverter.ToInt32(data, b + 4),
				BitConverter.ToInt16(data, b + 8),
				BitConverter.ToInt16(data, b + 10),
				BitConverter.ToInt32(data, b + 16),
				data[b + 12]));
		}

		List<BspClipNode> clipNodes = [];
		for (int offset = 0; offset + ClipNodeSize <= lumps[LumpClipNodes].Length; offset += ClipNodeSize)
		{
			int b = lumps[LumpClipNodes].Offset + offset;
			clipNodes.Add(new BspClipNode(
				BitConverter.ToInt32(data, b),
				BitConverter.ToInt16(data, b + 4),
				BitConverter.ToInt16(data, b + 6)));
		}

		List<BspLeaf> leaves = [];
		for (int offset = 0; offset + LeafSize <= lumps[LumpLeaves].Length; offset += LeafSize)
		{
			int b = lumps[LumpLeaves].Offset + offset;
			leaves.Add(new BspLeaf(
				BitConverter.ToInt32(data, b),
				BitConverter.ToInt32(data, b + 4),
				BitConverter.ToInt16(data, b + 8),
				BitConverter.ToInt16(data, b + 10),
				BitConverter.ToInt16(data, b + 12),
				BitConverter.ToInt16(data, b + 14),
				BitConverter.ToInt16(data, b + 16),
				BitConverter.ToInt16(data, b + 18),
				BitConverter.ToUInt16(data, b + 20),
				BitConverter.ToUInt16(data, b + 22)));
		}

		List<int> markSurfaces = [];
		for (int offset = 0; offset + 2 <= lumps[LumpMarkSurfaces].Length; offset += 2)
			markSurfaces.Add(BitConverter.ToUInt16(data, lumps[LumpMarkSurfaces].Offset + offset));

		List<BspEdge> edges = [];
		for (int offset = 0; offset + EdgeSize <= lumps[LumpEdges].Length; offset += EdgeSize)
		{
			int b = lumps[LumpEdges].Offset + offset;
			edges.Add(new BspEdge(BitConverter.ToUInt16(data, b), BitConverter.ToUInt16(data, b + 2)));
		}

		List<int> surfEdges = [];
		for (int offset = 0; offset + 4 <= lumps[LumpSurfEdges].Length; offset += 4)
			surfEdges.Add(BitConverter.ToInt32(data, lumps[LumpSurfEdges].Offset + offset));

		List<BspModel> models = [];
		for (int offset = 0; offset + ModelSize <= lumps[LumpModels].Length; offset += ModelSize)
		{
			int b = lumps[LumpModels].Offset + offset;
			models.Add(new BspModel(
				BitConverter.ToSingle(data, b),
				BitConverter.ToSingle(data, b + 4),
				BitConverter.ToSingle(data, b + 8),
				BitConverter.ToSingle(data, b + 12),
				BitConverter.ToSingle(data, b + 16),
				BitConverter.ToSingle(data, b + 20),
				new Vec3(BitConverter.ToSingle(data, b + 24), BitConverter.ToSingle(data, b + 28), BitConverter.ToSingle(data, b + 32)),
				BitConverter.ToInt32(data, b + 36),
				BitConverter.ToInt32(data, b + 40),
				BitConverter.ToInt32(data, b + 44),
				BitConverter.ToInt32(data, b + 48),
				BitConverter.ToInt32(data, b + 52),
				BitConverter.ToInt32(data, b + 56),
				BitConverter.ToInt32(data, b + 60)));
		}

		return new BspFile
		{
			Version = version,
			FileBytes = data.Length,
			Lumps = lumps,
			Entities = entities,
			Planes = planes,
			Textures = textures,
			Vertices = vertices,
			Nodes = nodes,
			TexInfos = texInfos,
			Faces = faces,
			ClipNodes = clipNodes,
			Leaves = leaves,
			MarkSurfaces = markSurfaces,
			Edges = edges,
			SurfEdges = surfEdges,
			Models = models,
			VisibilityBytes = lumps[LumpVisibility].Length,
			LightingBytes = lumps[LumpLighting].Length,
			TextureDataBytes = textureDataBytes,
		};
	}

	private static void ValidateLumpLengths((int Offset, int Length)[] lumps)
	{
		(int Lump, int RecordSize, string Name)[] fixedLumps =
		[
			(LumpPlanes, PlaneSize, "planes"),
			(LumpVertices, VertexSize, "vertices"),
			(LumpNodes, NodeSize, "nodes"),
			(LumpTexInfo, TexInfoSize, "texinfo"),
			(LumpFaces, FaceSize, "faces"),
			(LumpClipNodes, ClipNodeSize, "clipnodes"),
			(LumpLeaves, LeafSize, "leaves"),
			(LumpEdges, EdgeSize, "edges"),
			(LumpSurfEdges, 4, "surfedges"),
			(LumpModels, ModelSize, "models"),
			(LumpMarkSurfaces, 2, "marksurfaces"),
		];
		foreach ((int lump, int recordSize, string name) in fixedLumps)
		{
			int length = lumps[lump].Length;
			if (length % recordSize != 0)
				throw new InvalidDataException($"BSP {name} lump length {length} is not a multiple of its {recordSize}-byte record size.");
		}
	}

	private static (List<BspTexture> Textures, long DataBytes) ReadTextures(byte[] data, (int Offset, int Length) lump)
	{
		List<BspTexture> textures = [];
		long dataBytes = 0;
		if (lump.Length < 4)
			return (textures, dataBytes);

		int count = BitConverter.ToInt32(data, lump.Offset);
		if (count < 0 || 4 + (long)count * 4 > lump.Length)
			throw new InvalidDataException($"BSP texture lump declares {count} textures, which does not fit in {lump.Length} bytes.");

		for (int i = 0; i < count; i++)
		{
			int relative = BitConverter.ToInt32(data, lump.Offset + 4 + i * 4);
			if (relative < 0)
			{
				textures.Add(new BspTexture("", 0, 0, 0));
				continue;
			}
			if (relative + 40 > lump.Length)
				throw new InvalidDataException($"BSP texture {i} header lies outside the texture lump.");

			int b = lump.Offset + relative;
			string rawName = Encoding.ASCII.GetString(data, b, 16);
			int zero = rawName.IndexOf('\0');
			string name = zero >= 0 ? rawName[..zero] : rawName;
			int width = BitConverter.ToInt32(data, b + 16);
			int height = BitConverter.ToInt32(data, b + 20);
			if (width < 0 || height < 0)
				throw new InvalidDataException($"BSP texture {i} has negative dimensions ({width}x{height}).");
			if (width > 16384 || height > 16384)
				throw new InvalidDataException($"BSP texture {i} dimensions are implausibly large ({width}x{height}).");
			int[] offsets = new int[4];
			long bytes = 40;
			int largest = 0;
			for (int mip = 0; mip < 4; mip++)
			{
				offsets[mip] = BitConverter.ToInt32(data, b + 24 + mip * 4);
				if (offsets[mip] > 0)
					largest = Math.Max(largest, offsets[mip]);
			}
			// Total data spans from the miptex header to the end of the last mip level.
			if (largest > 0)
			{
				int last = 0;
				for (int mip = 0; mip < 4; mip++)
				{
					if (offsets[mip] <= 0)
						continue;
					int w = Math.Max(1, width >> mip);
					int h = Math.Max(1, height >> mip);
					last = Math.Max(last, offsets[mip] + w * h + 256 + 2);
				}
				bytes = last;
			}
			dataBytes += bytes;
			textures.Add(new BspTexture(name, width, height, bytes));
		}

		return (textures, dataBytes);
	}

	/// <summary>Parses the standard Quake/Half-Life entity block text into records.</summary>
	public static List<BspEntity> ParseEntities(string text)
	{
		var entities = new List<BspEntity>();
		int i = 0;
		while (i < text.Length)
		{
			int open = text.IndexOf('{', i);
			if (open < 0)
				break;
			int close = text.IndexOf('}', open + 1);
			if (close < 0)
				break;
			var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			int p = open + 1;
			while (p < close)
			{
				int keyStart = text.IndexOf('"', p);
				if (keyStart < 0 || keyStart >= close)
					break;
				int keyEnd = text.IndexOf('"', keyStart + 1);
				if (keyEnd < 0 || keyEnd >= close)
					break;
				int valueStart = text.IndexOf('"', keyEnd + 1);
				if (valueStart < 0 || valueStart >= close)
					break;
				int valueEnd = text.IndexOf('"', valueStart + 1);
				if (valueEnd < 0 || valueEnd >= close)
					break;
				string key = text[(keyStart + 1)..keyEnd];
				string value = text[(valueStart + 1)..valueEnd];
				if (key.Length > 0)
					values[key] = value;
				p = valueEnd + 1;
			}
			values.TryGetValue("classname", out string? className);
			entities.Add(new BspEntity(className ?? "", values));
			i = close + 1;
		}
		return entities;
	}

	/// <summary>Returns the face polygon vertices in winding order using the edge and surfedge tables.</summary>
	public IReadOnlyList<Vec3> GetFaceVertices(int faceIndex)
	{
		if (faceIndex < 0 || faceIndex >= Faces.Count)
			throw new ArgumentOutOfRangeException(nameof(faceIndex));
		BspFace face = Faces[faceIndex];
		if (face.EdgeCount < 3 || face.FirstEdge < 0)
			return [];
		List<Vec3> result = new(face.EdgeCount);
		for (int i = 0; i < face.EdgeCount; i++)
		{
			int index = face.FirstEdge + i;
			if (index < 0 || index >= SurfEdges.Count)
				return [];
			int signedEdge = SurfEdges[index];
			int edgeIndex = signedEdge >= 0 ? signedEdge : -signedEdge;
			if (edgeIndex < 0 || edgeIndex >= Edges.Count)
				return [];
			BspEdge edge = Edges[edgeIndex];
			int vertexIndex = signedEdge >= 0 ? edge.V0 : edge.V1;
			if (vertexIndex < 0 || vertexIndex >= Vertices.Count)
				return [];
			result.Add(Vertices[vertexIndex]);
		}
		return result;
	}

	/// <summary>Texture name used by a face, or an empty string when untextured.</summary>
	public string GetFaceTextureName(int faceIndex)
	{
		if (faceIndex < 0 || faceIndex >= Faces.Count)
			return "";
		BspFace face = Faces[faceIndex];
		if (face.TexInfoIndex < 0 || face.TexInfoIndex >= TexInfos.Count)
			return "";
		int textureIndex = TexInfos[face.TexInfoIndex].TextureIndex;
		if (textureIndex < 0 || textureIndex >= Textures.Count)
			return "";
		return Textures[textureIndex].Name;
	}

	/// <summary>World-space bounds of all vertices in the world model.</summary>
	public (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ) GetWorldBounds()
	{
		if (Models.Count > 0)
		{
			BspModel world = Models[0];
			return (world.MinX, world.MinY, world.MinZ, world.MaxX, world.MaxY, world.MaxZ);
		}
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

	/// <summary>Signed normal vector whose length is twice the polygon area (Newell's method).</summary>
	public static Vec3 NewellNormal(IReadOnlyList<Vec3> polygon)
	{
		double nx = 0, ny = 0, nz = 0;
		for (int i = 0; i < polygon.Count; i++)
		{
			Vec3 a = polygon[i];
			Vec3 b = polygon[(i + 1) % polygon.Count];
			nx += (a.Y - b.Y) * (a.Z + b.Z);
			ny += (a.Z - b.Z) * (a.X + b.X);
			nz += (a.X - b.X) * (a.Y + b.Y);
		}
		return new Vec3(nx * 0.5, ny * 0.5, nz * 0.5);
	}
}
