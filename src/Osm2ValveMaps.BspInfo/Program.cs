using System.Globalization;
using System.Text;

using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.BspInfo;

internal static class Program
{
	private const double UnitsPerMeter = 30.0;

	private static int Main(string[] args)
	{
		Console.OutputEncoding = Encoding.UTF8;
		if (args.Length == 0 || args.Any(arg => arg is "--help" or "-h" or "/?"))
		{
			PrintHelp(Console.Out);
			return args.Length == 0 ? 1 : 0;
		}

		string? path = null;
		bool json = false;
		bool showAllEntities = false;
		bool showMap = true;
		int mapWidth = 96;
		for (int i = 0; i < args.Length; i++)
		{
			switch (args[i])
			{
				case "--json":
					json = true;
					break;
				case "--entities":
				case "--all":
					showAllEntities = true;
					break;
				case "--no-map":
					showMap = false;
					break;
				case "--width":
					if (i + 1 < args.Length && int.TryParse(args[i + 1], out int width) && width >= 20 && width <= 400)
					{
						mapWidth = width;
						i++;
					}
					else
					{
						Console.Error.WriteLine("error: --width expects an integer from 20 to 400.");
						return 1;
					}
					break;
				default:
					if (args[i].StartsWith('-'))
					{
						Console.Error.WriteLine($"error: Unknown option: {args[i]}");
						return 1;
					}
					if (path is not null)
					{
						Console.Error.WriteLine("error: Only one BSP file can be inspected at a time.");
						return 1;
					}
					path = args[i];
					break;
			}
		}

		if (path is null)
		{
			Console.Error.WriteLine("error: A .bsp file path is required.");
			return 1;
		}
		if (!File.Exists(path))
		{
			Console.Error.WriteLine($"error: File not found: '{path}'.");
			return 1;
		}

		BspFile bsp;
		try
		{
			bsp = BspFile.Load(path);
		}
		catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
		{
			Console.Error.WriteLine($"error: {exception.Message}");
			return 2;
		}

		Report report = Analyze(bsp, path);
		if (json)
			Console.WriteLine(report.ToJsonString());
		else
			PrintReport(Console.Out, bsp, report, showMap, showAllEntities, mapWidth);
		return 0;
	}

	private static void PrintHelp(TextWriter writer)
	{
		writer.WriteLine("bspinfo - inspect a compiled GoldSrc BSP map (version 30) from the terminal");
		writer.WriteLine();
		writer.WriteLine("Usage: bspinfo <map.bsp> [options]");
		writer.WriteLine();
		writer.WriteLine("  --entities   list every entity with its key/values (default: grouped counts)");
		writer.WriteLine("  --no-map     do not print the top-down ASCII map");
		writer.WriteLine("  --width <n>  ASCII map width in columns (default 96)");
		writer.WriteLine("  --json       print the full report as JSON");
		writer.WriteLine("  --help       show this help");
		writer.WriteLine();
		writer.WriteLine("The report covers file layout, world bounds, models, entities, brush/texture");
		writer.WriteLine("sizes, face and clipnode counts against GoldSrc limits, and textures embedded");
		writer.WriteLine("in the BSP with their pixel size and face area.");
	}

	private sealed record TextureStat(string Name, int Width, int Height, long Bytes, int Faces, double AreaUnits, double FootprintAreaUnits, double MinZ, double MaxZ)
	{
		public double AreaSquareMeters => AreaUnits / (UnitsPerMeter * UnitsPerMeter);
		public double FootprintSquareMeters => FootprintAreaUnits / (UnitsPerMeter * UnitsPerMeter);
	}

	private sealed record EntityStat(string ClassName, int Count);

	private sealed record LimitStat(string Resource, int Count, int Limit, double Percent);

	private sealed record Report(
		string Path,
		long FileBytes,
		int Version,
		string VersionName,
		double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ,
		int Models,
		int Entities,
		int Planes,
		int Vertices,
		int Nodes,
		int Leaves,
		int Faces,
		int ClipNodes,
		int TexInfos,
		int Textures,
		int EmbeddedTextures,
		int MarkSurfaces,
		int Edges,
		int SurfEdges,
		long LightingBytes,
		long VisibilityBytes,
		long TextureDataBytes,
		int WorldFaces,
		double WorldSurfaceSquareMeters,
		double WorldFootprintSquareMeters,
		IReadOnlyList<EntityStat> EntityCounts,
		IReadOnlyList<TextureStat> TextureStats,
		IReadOnlyList<LimitStat> Limits)
	{
		/// <summary>Writes the report as JSON without reflection, so NativeAOT publish stays warning-free.</summary>
		public string ToJsonString()
		{
			CultureInfo c = CultureInfo.InvariantCulture;
			var sb = new StringBuilder();
			sb.Append("{\n");
			sb.Append("  \"path\": ").Append(JsonString(Path)).Append(",\n");
			sb.Append(string.Create(c, $"  \"fileBytes\": {FileBytes},\n"));
			sb.Append(string.Create(c, $"  \"version\": {Version},\n"));
			sb.Append("  \"versionName\": ").Append(JsonString(VersionName)).Append(",\n");
			sb.Append(string.Create(c, $"  \"bounds\": {{\"minX\": {MinX}, \"minY\": {MinY}, \"minZ\": {MinZ}, \"maxX\": {MaxX}, \"maxY\": {MaxY}, \"maxZ\": {MaxZ}}},\n"));
			sb.Append(string.Create(c, $"  \"models\": {Models},\n  \"entities\": {Entities},\n"));
			sb.Append("  \"geometry\": {");
			sb.Append(string.Create(c, $"\"planes\": {Planes}, \"vertices\": {Vertices}, \"nodes\": {Nodes}, \"leaves\": {Leaves}, \"faces\": {Faces}, \"worldFaces\": {WorldFaces}, \"clipnodes\": {ClipNodes}, \"texinfo\": {TexInfos}, \"markSurfaces\": {MarkSurfaces}, \"edges\": {Edges}, \"surfEdges\": {SurfEdges}"));
			sb.Append("},\n");
			sb.Append(string.Create(c, $"  \"textures\": {Textures},\n  \"embeddedTextures\": {EmbeddedTextures},\n  \"lightingBytes\": {LightingBytes},\n  \"visibilityBytes\": {VisibilityBytes},\n  \"textureDataBytes\": {TextureDataBytes},\n"));
			sb.Append(string.Create(c, $"  \"worldSurfaceSquareMeters\": {Math.Round(WorldSurfaceSquareMeters, 2)},\n  \"worldFootprintSquareMeters\": {Math.Round(WorldFootprintSquareMeters, 2)},\n"));

			sb.Append("  \"entityCounts\": [");
			for (int i = 0; i < EntityCounts.Count; i++)
			{
				if (i > 0) sb.Append(", ");
				sb.Append(string.Create(c, $"{{\"classname\": {JsonString(EntityCounts[i].ClassName)}, \"count\": {EntityCounts[i].Count}}}"));
			}
			sb.Append("],\n");

			sb.Append("  \"textureStats\": [");
			for (int i = 0; i < TextureStats.Count; i++)
			{
				TextureStat t = TextureStats[i];
				if (i > 0) sb.Append(", ");
				sb.Append(string.Create(c, $"{{\"name\": {JsonString(t.Name)}, \"width\": {t.Width}, \"height\": {t.Height}, \"bytes\": {t.Bytes}, \"faces\": {t.Faces}, \"areaSquareMeters\": {Math.Round(t.AreaSquareMeters, 2)}, \"footprintSquareMeters\": {Math.Round(t.FootprintSquareMeters, 2)}, \"minZ\": {t.MinZ}, \"maxZ\": {t.MaxZ}}}"));
			}
			sb.Append("],\n");

			sb.Append("  \"limits\": [");
			for (int i = 0; i < Limits.Count; i++)
			{
				LimitStat l = Limits[i];
				if (i > 0) sb.Append(", ");
				sb.Append(string.Create(c, $"{{\"resource\": {JsonString(l.Resource)}, \"count\": {l.Count}, \"limit\": {l.Limit}, \"percent\": {Math.Round(l.Percent, 2)}}}"));
			}
			sb.Append("]\n}\n");
			return sb.ToString();
		}

		private static string JsonString(string value)
		{
			var sb = new StringBuilder(value.Length + 2);
			sb.Append('"');
			foreach (char ch in value)
			{
				switch (ch)
				{
					case '"': sb.Append("\\\""); break;
					case '\\': sb.Append("\\\\"); break;
					case '\n': sb.Append("\\n"); break;
					case '\r': sb.Append("\\r"); break;
					case '\t': sb.Append("\\t"); break;
					default:
						if (ch < 0x20) sb.Append(string.Create(CultureInfo.InvariantCulture, $"\\u{(int)ch:x4}"));
						else sb.Append(ch);
						break;
				}
			}
			sb.Append('"');
			return sb.ToString();
		}
	}

	private static Report Analyze(BspFile bsp, string path)
	{
		var (minX, minY, minZ, maxX, maxY, maxZ) = bsp.GetWorldBounds();
		int worldFaces = bsp.Models.Count > 0 ? bsp.Models[0].FaceCount : bsp.Faces.Count;
		int firstWorldFace = bsp.Models.Count > 0 ? bsp.Models[0].FirstFace : 0;

		Dictionary<int, (int Faces, double Area, double Footprint, double MinZ, double MaxZ)> perTexture = [];
		double totalArea = 0;
		double totalFootprint = 0;
		for (int i = 0; i < worldFaces && firstWorldFace + i < bsp.Faces.Count; i++)
		{
			int faceIndex = firstWorldFace + i;
			IReadOnlyList<Vec3> polygon = bsp.GetFaceVertices(faceIndex);
			if (polygon.Count < 3)
				continue;
			Vec3 n = BspFile.NewellNormal(polygon);
			double area = Math.Sqrt(n.X * n.X + n.Y * n.Y + n.Z * n.Z);
			if (area <= 0)
				continue;
			double footprint = Math.Abs(n.Z);
			totalArea += area;
			totalFootprint += footprint;

			int texInfoIndex = bsp.Faces[faceIndex].TexInfoIndex;
			int textureIndex = texInfoIndex >= 0 && texInfoIndex < bsp.TexInfos.Count ? bsp.TexInfos[texInfoIndex].TextureIndex : -1;
			double faceMinZ = polygon.Min(v => v.Z);
			double faceMaxZ = polygon.Max(v => v.Z);
			if (!perTexture.TryGetValue(textureIndex, out var current))
				current = (0, 0, 0, double.MaxValue, double.MinValue);
			perTexture[textureIndex] = (
				current.Faces + 1,
				current.Area + area,
				current.Footprint + footprint,
				Math.Min(current.MinZ, faceMinZ),
				Math.Max(current.MaxZ, faceMaxZ));
		}

		List<TextureStat> textureStats = [];
		for (int i = 0; i < bsp.Textures.Count; i++)
		{
			if (!perTexture.TryGetValue(i, out var stat))
				continue;
			BspTexture texture = bsp.Textures[i];
			textureStats.Add(new TextureStat(texture.Name.Length == 0 ? $"#{i}" : texture.Name, texture.Width, texture.Height, texture.DataBytes, stat.Faces, stat.Area, stat.Footprint, stat.MinZ, stat.MaxZ));
		}
		textureStats = textureStats.OrderByDescending(item => item.AreaUnits).ToList();

		List<EntityStat> entityCounts = bsp.Entities
			.GroupBy(entity => entity.ClassName.Length == 0 ? "(none)" : entity.ClassName, StringComparer.OrdinalIgnoreCase)
			.Select(group => new EntityStat(group.Key, group.Count()))
			.OrderByDescending(item => item.Count)
			.ThenBy(item => item.ClassName, StringComparer.OrdinalIgnoreCase)
			.ToList();

		(int Count, int Limit)[] values =
		[
			(bsp.Models.Count, BspFile.GoldSrcLimits["models"]),
			(bsp.Planes.Count, BspFile.GoldSrcLimits["planes"]),
			(bsp.Textures.Count, BspFile.GoldSrcLimits["textures"]),
			(bsp.Vertices.Count, BspFile.GoldSrcLimits["vertices"]),
			(bsp.Nodes.Count, BspFile.GoldSrcLimits["nodes"]),
			(bsp.TexInfos.Count, BspFile.GoldSrcLimits["texinfo"]),
			(bsp.Faces.Count, BspFile.GoldSrcLimits["faces"]),
			(bsp.ClipNodes.Count, BspFile.GoldSrcLimits["clipnodes"]),
			(bsp.Leaves.Count, BspFile.GoldSrcLimits["leaves"]),
			(bsp.MarkSurfaces.Count, BspFile.GoldSrcLimits["marksurfaces"]),
			(bsp.Edges.Count, BspFile.GoldSrcLimits["edges"]),
			(bsp.SurfEdges.Count, BspFile.GoldSrcLimits["surfedges"]),
		];
		string[] names = ["models", "planes", "textures", "vertices", "nodes", "texinfo", "faces", "clipnodes", "leaves", "marksurfaces", "edges", "surfedges"];
		List<LimitStat> limits = [];
		for (int i = 0; i < values.Length; i++)
			limits.Add(new LimitStat(names[i], values[i].Count, values[i].Limit, 100.0 * values[i].Count / values[i].Limit));

		return new Report(
			Path.GetFileName(path),
			bsp.FileBytes,
			bsp.Version,
			"GoldSrc BSP30",
			minX, minY, minZ, maxX, maxY, maxZ,
			bsp.Models.Count,
			bsp.Entities.Count,
			bsp.Planes.Count,
			bsp.Vertices.Count,
			bsp.Nodes.Count,
			bsp.Leaves.Count,
			bsp.Faces.Count,
			bsp.ClipNodes.Count,
			bsp.TexInfos.Count,
			bsp.Textures.Count,
			bsp.Textures.Count(texture => !texture.IsEmpty),
			bsp.MarkSurfaces.Count,
			bsp.Edges.Count,
			bsp.SurfEdges.Count,
			bsp.LightingBytes,
			bsp.VisibilityBytes,
			bsp.TextureDataBytes,
			worldFaces,
			totalArea / (UnitsPerMeter * UnitsPerMeter),
			totalFootprint / (UnitsPerMeter * UnitsPerMeter),
			entityCounts,
			textureStats,
			limits);
	}

	private static void PrintReport(TextWriter writer, BspFile bsp, Report report, bool showMap, bool showAllEntities, int mapWidth)
	{
		CultureInfo c = CultureInfo.InvariantCulture;
		writer.WriteLine($"BSP: {report.Path}");
		writer.WriteLine(string.Create(c, $"  version    {report.Version} ({report.VersionName})"));
		writer.WriteLine(string.Create(c, $"  file size  {report.FileBytes:N0} bytes"));
		writer.WriteLine(string.Create(c, $"  world size {report.MaxX - report.MinX:N0} x {report.MaxY - report.MinY:N0} x {report.MaxZ - report.MinZ:N0} units  ({((report.MaxX - report.MinX) / UnitsPerMeter):F1} x {((report.MaxY - report.MinY) / UnitsPerMeter):F1} x {((report.MaxZ - report.MinZ) / UnitsPerMeter):F1} m at 30 u/m)"));
		writer.WriteLine(string.Create(c, $"  bounds     X {report.MinX:F0}..{report.MaxX:F0}, Y {report.MinY:F0}..{report.MaxY:F0}, Z {report.MinZ:F0}..{report.MaxZ:F0}"));
		writer.WriteLine();

		writer.WriteLine("Lump directory:");
		writer.WriteLine("  #  name          offset     length    bytes");
		string[] lumpNames = ["entities", "planes", "textures", "vertices", "visibility", "nodes", "texinfo", "faces", "lighting", "clipnodes", "leaves", "marksurfaces", "edges", "surfedges", "models"];
		for (int i = 0; i < lumpNames.Length; i++)
			writer.WriteLine(string.Create(c, $"  {i,2} {lumpNames[i],-13} {bsp.Lumps[i].Offset,7} {bsp.Lumps[i].Length,10} {bsp.Lumps[i].Length:N0}"));
		writer.WriteLine();

		writer.WriteLine("Geometry:");
		writer.WriteLine(string.Create(c, $"  models       {report.Models,8}    (world faces {report.WorldFaces}, surface {report.WorldSurfaceSquareMeters:N1} m2, ground footprint {report.WorldFootprintSquareMeters:N1} m2)"));
		writer.WriteLine(string.Create(c, $"  planes       {report.Planes,8}"));
		writer.WriteLine(string.Create(c, $"  vertices     {report.Vertices,8}"));
		writer.WriteLine(string.Create(c, $"  nodes        {report.Nodes,8}"));
		writer.WriteLine(string.Create(c, $"  leaves       {report.Leaves,8}"));
		writer.WriteLine(string.Create(c, $"  faces        {report.Faces,8}"));
		writer.WriteLine(string.Create(c, $"  clipnodes    {report.ClipNodes,8}"));
		writer.WriteLine(string.Create(c, $"  texinfo      {report.TexInfos,8}"));
		writer.WriteLine(string.Create(c, $"  textures     {report.Textures,8}    (embedded miptex {report.EmbeddedTextures}, texture data {report.TextureDataBytes:N0} bytes)"));
		writer.WriteLine(string.Create(c, $"  marksurfaces {report.MarkSurfaces,8}"));
		writer.WriteLine(string.Create(c, $"  edges        {report.Edges,8}    (surfedges {report.SurfEdges:N0})"));
		writer.WriteLine(string.Create(c, $"  lighting     {report.LightingBytes,8} bytes   visibility {report.VisibilityBytes:N0} bytes"));
		writer.WriteLine();

		writer.WriteLine("Limits (modern GoldSrc compiler chart, docs/ENGINE_LIMITS.md):");
		foreach (LimitStat limit in report.Limits)
		{
			string status = limit.Percent > 100 ? "OVER LIMIT" : limit.Percent > 85 ? "near limit" : "ok";
			writer.WriteLine(string.Create(c, $"  {limit.Resource,-13} {limit.Count,8} / {limit.Limit,8}  ({limit.Percent,5:F1}%)  {status}"));
		}
		writer.WriteLine();

		writer.WriteLine($"Textures in the BSP ({report.TextureStats.Count} used by world faces):");
		writer.WriteLine("  texture             size px      size m @30u/m     faces   area m2  ground m2   height range (units)");
		foreach (TextureStat texture in report.TextureStats)
		{
			string size = texture.Width > 0 ? $"{texture.Width}x{texture.Height}" : "?";
			string meters = texture.Width > 0
				? string.Create(c, $"{texture.Width / UnitsPerMeter:F2} x {texture.Height / UnitsPerMeter:F2}")
				: "?";
			writer.WriteLine(string.Create(c, $"  {texture.Name,-18} {size,-11}  {meters,-16} {texture.Faces,6} {texture.AreaSquareMeters,9:F1} {texture.FootprintSquareMeters,10:F1}   {texture.MinZ:F0}..{texture.MaxZ:F0}"));
		}
		writer.WriteLine();

		writer.WriteLine($"Entities: {report.Entities}");
		foreach (EntityStat entity in report.EntityCounts)
			writer.WriteLine(string.Create(c, $"  {entity.ClassName,-24} {entity.Count,6}"));
		int listed = 0;
		int entityLimit = showAllEntities ? int.MaxValue : 24;
		foreach (BspEntity entity in bsp.Entities)
		{
			if (listed >= entityLimit)
				break;
			if (entity.ClassName is "worldspawn" && !showAllEntities)
				continue;
			Vec3? origin = entity.Origin;
			if (showAllEntities)
			{
				writer.WriteLine($"  [{entity.ClassName}]");
				foreach ((string key, string value) in entity.KeyValues)
					writer.WriteLine($"    \"{key}\" \"{value}\"");
			}
			else
			{
				string position = origin is Vec3 p
					? string.Create(c, $"({p.X:F0}, {p.Y:F0}, {p.Z:F0})")
					: "(no origin)";
				string target = entity.KeyValues.TryGetValue("targetname", out string? name) ? $" name={name}" : "";
				writer.WriteLine($"  {entity.ClassName,-24} {position}{target}");
			}
			listed++;
		}
		if (!showAllEntities && report.Entities > listed + 1)
			writer.WriteLine($"  ... {report.Entities - listed - 1} more (use --entities to list all)");
		writer.WriteLine();

		if (showMap)
			PrintAsciiMap(writer, bsp, report, mapWidth);
	}

	private static void PrintAsciiMap(TextWriter writer, BspFile bsp, Report report, int width)
	{
		if (bsp.Models.Count == 0 || report.MaxX <= report.MinX || report.MaxY <= report.MinY)
			return;

		double spanX = report.MaxX - report.MinX;
		double spanY = report.MaxY - report.MinY;
		int cols = Math.Clamp(width, 20, 400);
		double cellX = spanX / cols;
		double cellY = cellX;
		int rows = Math.Clamp((int)Math.Ceiling(spanY / cellY), 8, 160);
		char[,] grid = new char[rows, cols];
		for (int r = 0; r < rows; r++)
			for (int k = 0; k < cols; k++)
				grid[r, k] = ' ';

		int firstFace = bsp.Models[0].FirstFace;
		int faceCount = Math.Min(bsp.Models[0].FaceCount, bsp.Faces.Count - firstFace);
		for (int i = 0; i < faceCount; i++)
		{
			int faceIndex = firstFace + i;
			IReadOnlyList<Vec3> polygon = bsp.GetFaceVertices(faceIndex);
			if (polygon.Count < 3)
				continue;
			string texture = bsp.GetFaceTextureName(faceIndex);
			char symbol = Classify(texture);
			if (symbol == ' ')
				continue;
			Vec3 normal = BspFile.NewellNormal(polygon);
			double area = Math.Sqrt(normal.X * normal.X + normal.Y * normal.Y + normal.Z * normal.Z);
			bool horizontal = area > 0 && Math.Abs(normal.Z) / area > 0.7;
			if (horizontal)
				FillPolygon(grid, polygon, symbol, report, rows, cols, cellX, cellY);
			else
				for (int e = 0; e < polygon.Count; e++)
					DrawLine(grid, polygon[e], polygon[(e + 1) % polygon.Count], symbol, report, rows, cols, cellX, cellY);
		}

		writer.WriteLine($"Top-down view (X east, Y north), {cols}x{rows} cells, cell = {cellX:F0} x {cellY:F0} units:");
		writer.WriteLine("Legend: # wall/building  ^ roof  . floor/ground  = road  ~ water  + rail/steel  T tree/wood  | fence  ! sign/sky-adjacent prop  * other");
		writer.WriteLine("+" + new string('-', cols) + "+");
		for (int r = 0; r < rows; r++)
		{
			writer.Write('|');
			for (int k = 0; k < cols; k++)
				writer.Write(grid[r, k]);
			writer.WriteLine('|');
		}
		writer.WriteLine("+" + new string('-', cols) + "+");
		writer.WriteLine();

		static void SetCell(char[,] grid, int row, int col, char symbol, bool overwrite)
		{
			if (row < 0 || row >= grid.GetLength(0) || col < 0 || col >= grid.GetLength(1))
				return;
			if (grid[row, col] == ' ' || overwrite)
				grid[row, col] = symbol;
		}

		static void DrawLine(char[,] grid, Vec3 a, Vec3 b, char symbol, Report report, int rows, int cols, double cellX, double cellY)
		{
			int x0 = (int)((a.X - report.MinX) / cellX);
			int y0 = rows - 1 - (int)((a.Y - report.MinY) / cellY);
			int x1 = (int)((b.X - report.MinX) / cellX);
			int y1 = rows - 1 - (int)((b.Y - report.MinY) / cellY);
			int dx = Math.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
			int dy = -Math.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
			int err = dx + dy;
			int guard = dx + Math.Abs(dy) + 2;
			while (guard-- > 0)
			{
				SetCell(grid, y0, x0, symbol, overwrite: true);
				if (x0 == x1 && y0 == y1)
					break;
				int e2 = 2 * err;
				if (e2 >= dy) { err += dy; x0 += sx; }
				if (e2 <= dx) { err += dx; y0 += sy; }
			}
		}

		static void FillPolygon(char[,] grid, IReadOnlyList<Vec3> polygon, char symbol, Report report, int rows, int cols, double cellX, double cellY)
		{
			double minPolyX = polygon.Min(v => v.X), maxPolyX = polygon.Max(v => v.X);
			double minPolyY = polygon.Min(v => v.Y), maxPolyY = polygon.Max(v => v.Y);
			int col0 = Math.Max(0, (int)((minPolyX - report.MinX) / cellX));
			int col1 = Math.Min(cols - 1, (int)((maxPolyX - report.MinX) / cellX));
			int row0 = Math.Max(0, rows - 1 - (int)((maxPolyY - report.MinY) / cellY));
			int row1 = Math.Min(rows - 1, rows - 1 - (int)((minPolyY - report.MinY) / cellY));
			for (int r = row0; r <= row1; r++)
			{
				double y = report.MinY + (rows - 1 - r + 0.5) * cellY;
				for (int k = col0; k <= col1; k++)
				{
					double x = report.MinX + (k + 0.5) * cellX;
					if (PointInPolygon(polygon, x, y))
						SetCell(grid, r, k, symbol, overwrite: true);
				}
			}
		}

		static bool PointInPolygon(IReadOnlyList<Vec3> polygon, double x, double y)
		{
			bool inside = false;
			for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
			{
				Vec3 a = polygon[i], b = polygon[j];
				if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X)
					inside = !inside;
			}
			return inside;
		}
	}

	/// <summary>Maps a GoldSrc texture name to a single-character class for the ASCII preview.</summary>
	public static char Classify(string texture)
	{
		string upper = texture.ToUpperInvariant();
		if (upper.Length == 0)
			return '?';
		if (upper == "SKY" || upper.StartsWith("SKY", StringComparison.Ordinal))
			return ' ';
		if (upper.Contains("WATER") || upper.StartsWith("+0", StringComparison.Ordinal) || upper.Contains("SLIME") || upper.Contains("LAVA"))
			return '~';
		if (upper.Contains("RAIL") || upper.Contains("STEEL") || upper.Contains("METAL"))
			return '+';
		if (upper.Contains("FENCE") || upper.Contains("WIRE") || upper.Contains("BARRIER"))
			return '|';
		if (upper.Contains("TREE") || upper.Contains("WOOD") || upper.Contains("LEAF") || upper.Contains("PLANT") || upper.Contains("GRASS"))
			return 'T';
		if (upper.Contains("PAVE2") || upper.Contains("ASPHALT") || upper.Contains("ROAD"))
			return '=';
		if (upper.Contains("LABFLR") || upper.Contains("FLOOR") || upper.Contains("GROUND") || upper.Contains("PAVE1") || upper.Contains("CONCRETE") || upper.Contains("GRASSFLOOR"))
			return '.';
		if (upper.Contains("LABW7B") || upper.Contains("ROOF"))
			return '^';
		if (upper.Contains("LABW") || upper.Contains("WALL") || upper.Contains("BRICK") || upper.Contains("STONE"))
			return '#';
		if (upper.StartsWith("AAATRIGGER", StringComparison.Ordinal) || upper.Contains("TRIGGER") || upper.Contains("SIGN") || upper.Contains("LIGHT"))
			return '!';
		return '*';
	}
}
