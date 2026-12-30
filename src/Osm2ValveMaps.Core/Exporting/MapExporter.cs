using Sledge.Formats.Map.Formats;
using Sledge.Formats.Map.Objects;

namespace Osm2ValveMaps.Core;

/// <summary>Valve 220 .map exporter for the selected target profile.</summary>
public static class MapExporter
{
	private const string Skyname = "sky_day01_01";
	private const string TriggerMaterial = "AAATRIGGER";
	private const double SourcePlayerSpawnHeight = 1.0; // Source player origin is at the feet.
	private const double GoldSrcPlayerSpawnHeight = 36.0; // GoldSrc player hull is centred on the origin.
	private const double MaximumCoordinateGridUnits = 1.0;
	private const double ReferenceUnitsPerMeter = 30.0; // Preserve about 3.3 cm of coordinate detail at smaller scales.
	private const int MaximumConvexCorners = 12; // GoldSrc face cap stays well below hlbsp MAXPOINTS.

	// Every ribbon and road is one brush per centreline segment, so a curve with 20 nodes
	// costs 20 brushes and 120 planes. Douglas-Peucker drops points that sit on the chord.
	// The allowed sideways move is half the feature width, capped at 0.35 m: a 6.5 m road
	// may straighten a little, a 0.3 m fence or a 0.08 m wire keeps its line.
	private const double MaximumCenterlineToleranceMeters = 0.35;

	/// <summary>Segments shorter than this are duplicate points, not geometry.</summary>
	private const double MinimumSegmentMeters = 0.05;

	/// <summary>Sideways move a centreline of the given width may take when simplified.</summary>
	public static double CenterlineToleranceMeters(double widthMeters) =>
		Math.Clamp(widthMeters * 0.5, MinimumSegmentMeters, MaximumCenterlineToleranceMeters);

	public sealed record MapExportResult(
		int Brushes,
		int Entities,
		int PlaneDefinitions,
		int DiscardedDegenerateParts,
		int HiddenBrushesRemoved = 0,
		MapStats? Stats = null);

	/// <summary>What one source layer wrote, by brush ordinal, so dropped brushes can be traced.</summary>
	private readonly record struct ExportSection(string Name, int FirstBrush, int Brushes, int Planes, int Entities);

	/// <summary>How far outside a plane a corner may sit and still count as inside the brush.</summary>
	private const double HiddenBrushEpsilon = 0.1;

	/// <summary>Side of one grid cell used to find containing brushes, in map units (~17 m).</summary>
	private const double HiddenBrushCellUnits = 512;

	/// <summary>A brush covering more cells than this stays out of the grid and is always tested.</summary>
	private const int HiddenBrushMaxCells = 16;

	public static MapExportResult Export(string path, MapLayout layout, MapOptions options, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		ArgumentNullException.ThrowIfNull(layout);
		ArgumentNullException.ThrowIfNull(options);
		options.Validate();

		TargetProfile profile = options.TargetProfile;
		MaterialPalette palette = MaterialPalette.ForProfile(profile, options.Materials);
		ShellGeometry shell = ShellGeometry.Compute(layout, options, profile, $".map ({profile.Name})");
		double unitsPerMeter = options.UnitsPerMeter;

		int brushCount = 0;
		int planeDefinitions = 0;
		int discardedDegenerateParts = 0;
		int entityCount = 2;
		int brushModel = 1;
		var sections = new List<ExportSection>();
		using StreamWriter sw = ExportHelpers.CreateWriter(path);

		sw.Write($"// Game: {profile.GameTitle}\n");
		sw.Write("// Format: Valve\n");
		if (ExportHelpers.SourceNameComment(options.SourceDisplayName, "// Name: ") is string nameComment)
			sw.Write(nameComment);
		sw.Write("\n{\n");
		sw.Write($"\"wad\" \"{options.Wad ?? string.Empty}\"\n");
		sw.Write("\"classname\" \"worldspawn\"\n");
		sw.Write("\"mapversion\" \"220\"\n");
		sw.Write($"\"skyname\" \"{Skyname}\"\n");

		int sectionBrush = brushCount, sectionPlanes = planeDefinitions, sectionEntities = entityCount;
		foreach (PlacedBuilding building in layout.Buildings)
		{
			cancellationToken.ThrowIfCancellationRequested();
			var extent = BuildingVerticalExtent.Resolve(building.Height, building.MinHeight);
			double bottomMeters = extent.BottomMeters + building.GroundHeightMeters;
			double topMeters = extent.TopMeters + building.GroundHeightMeters;
			bool pitched = RoofGeometry.IsPitched(building.Source.RoofShape);

			foreach (Polygon sourcePart in building.Parts)
			{
				List<Polygon> parts = PrepareGoldSrcParts(sourcePart, unitsPerMeter);
				if (parts.Count == 0)
				{
					discardedDegenerateParts++;
					continue;
				}

				foreach (Polygon part in parts)
				{
					double roofHeight = pitched ? RoofGeometry.HeightMeters(building, part) : 0;
					double eaveMeters = pitched
						? RoofGeometry.EaveTopMeters(building.Source, bottomMeters, topMeters, roofHeight)
						: topMeters;
					double h1 = bottomMeters * unitsPerMeter;
					double h2 = eaveMeters * unitsPerMeter;

					sw.Write("\n{\n");
					brushCount++;
					planeDefinitions += part.Count + 2;

					for (int j = 0; j < part.Count; j++)
					{
						// Local footprints are stored with Z north while Hammer uses +Y north;
						// reverse the horizontal traversal to keep the wall planes outward-consistent.
						Vec3 a = part.At(j + 1);
						Vec3 b = part.At(j);
						Vec3 v1 = ExportHelpers.ToMapCoordinates(a, bottomMeters, unitsPerMeter);
						Vec3 v2 = ExportHelpers.ToMapCoordinates(b, bottomMeters, unitsPerMeter);
						Vec3 v3 = ExportHelpers.ToMapCoordinates(b, eaveMeters, unitsPerMeter);
						Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();
						WriteFace(sw, v1, v2, v3, palette.Wall, uaxis, new Vec3(0, 0, -1));
					}

					// Top and bottom planes use fixed triangles on the horizontal planes z = h2 / h1.
					WriteFace(sw,
						new Vec3(0, 50, h2), new Vec3(50, 50, h2), new Vec3(50, 0, h2),
						palette.Roof, new Vec3(1, 0, 0), new Vec3(0, -1, 0));
					WriteFace(sw,
						new Vec3(0, 50, h1), new Vec3(0, 0, h1), new Vec3(50, 0, h1),
						palette.Ceiling, new Vec3(1, 0, 0), new Vec3(0, -1, 0));

					sw.Write("}\n");

					if (pitched)
						WriteRoofBrush(sw, part, eaveMeters, roofHeight, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, RoofGeometry.Form(building.Source.RoofShape), RoofGeometry.RidgeAxis(building.Source, part));
				}
			}
		}

		sections.Add(new ExportSection("buildings", sectionBrush, brushCount - sectionBrush, planeDefinitions - sectionPlanes, entityCount - sectionEntities));

		sectionBrush = brushCount;
		sectionPlanes = planeDefinitions;
		sectionEntities = entityCount;
		IReadOnlyList<(Vec3 Min, Vec3 Max)> boxes = shell.Boxes;
		for (int i = 0; i < boxes.Count; i++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			string material = i == 1 ? palette.Ground : palette.Sky;
			WriteBoxSolid(sw, boxes[i].Min, boxes[i].Max, material);
			brushCount++;
			planeDefinitions += 6;
		}

		sections.Add(new ExportSection("shell", sectionBrush, brushCount - sectionBrush, planeDefinitions - sectionPlanes, entityCount - sectionEntities));

		// Roads and vegetation are world geometry and must be emitted inside worldspawn.
		sectionBrush = brushCount;
		sectionPlanes = planeDefinitions;
		sectionEntities = entityCount;
		ExportRoads(sw, layout, options, profile, palette, unitsPerMeter, ref brushCount, ref planeDefinitions, ref brushModel, ref entityCount);
		sections.Add(new ExportSection("roads", sectionBrush, brushCount - sectionBrush, planeDefinitions - sectionPlanes, entityCount - sectionEntities));
		sectionBrush = brushCount;
		sectionPlanes = planeDefinitions;
		sectionEntities = entityCount;
		ExportVegetation(sw, layout, options, profile, palette, unitsPerMeter, ref brushCount, ref planeDefinitions, ref brushModel, ref entityCount);
		sections.Add(new ExportSection("vegetation", sectionBrush, brushCount - sectionBrush, planeDefinitions - sectionPlanes, entityCount - sectionEntities));
		ExportLayerFeatures(sw, layout, palette, unitsPerMeter, ref brushCount, ref planeDefinitions, sections);

		sw.Write("}\n"); // end world

		sw.Write("\n{\n");
		sw.Write("\"classname\" \"light_environment\"\n");
		sw.Write($"\"origin\" \"{shell.LightOrigin}\"\n");
		sw.Write("\"angles\" \"0 345 0\"\n");
		sw.Write("\"pitch\" \"-60\"\n");
		sw.Write("\"_light\" \"255 255 255 200\"\n");
		sw.Write("\"_ambient\" \"255 255 255 20\"\n");
		sw.Write("}\n");

		Vec3 spawn = shell.SpawnPlanPosition;
		double spawnHeight = profile.Family == EngineFamily.Source ? SourcePlayerSpawnHeight : GoldSrcPlayerSpawnHeight;
		Vec3 plannedOrigin = new(spawn.X, spawn.Y, spawnHeight);
		sw.Write("\n{\n");
		sw.Write($"\"classname\" \"{profile.SpawnClass}\"\n");
		sw.Write($"\"origin\" \"{plannedOrigin}\"\n");
		sw.Write("\"angles\" \"0 0 0\"\n");
		sw.Write("}\n");

		// func_buyzone: Counter-Strike buy zone, required for cs16 playability.
		// Placed at the player spawn position with a 256×256×128 unit volume.
		// The brush is written as a solid box inside the entity block.
		if (profile.Name == "cs16")
		{
			const double buyzoneHalfSize = 128; // units (half of 256)
			const double buyzoneHeight = 128; // units
			var buyzoneMin = new Vec3(spawn.X - buyzoneHalfSize, spawn.Y - buyzoneHalfSize, spawnHeight - 36); // ground level
			var buyzoneMax = new Vec3(spawn.X + buyzoneHalfSize, spawn.Y + buyzoneHalfSize, spawnHeight - 36 + buyzoneHeight);
			sw.Write("\n{\n");
			sw.Write("\"classname\" \"func_buyzone\"\n");
			sw.Write($"\"origin\" \"{new Vec3(spawn.X, spawn.Y, spawnHeight)}\"\n");
			sw.Write("\"angles\" \"0 0 0\"\n");
			sw.Write($"\"model\" \"*{brushModel++}\"\n");
			WriteBoxSolid(sw, buyzoneMin, buyzoneMax, TriggerMaterial, leadingNewline: false);
			brushCount++;
			planeDefinitions += 6;
			sw.Write("}\n");
			entityCount++;
		}

		sections.Add(new ExportSection("light and spawn", 0, 0, 0, profile.Name == "cs16" ? 3 : 2));

		sectionBrush = brushCount;
		sectionPlanes = planeDefinitions;
		sectionEntities = entityCount;
		if (options.CampaignGates is { Count: > 0 } gates)
		{
			if (profile.Family != EngineFamily.GoldSrc)
				throw new ArgumentException("Campaign transitions are only supported for GoldSrc profiles.", nameof(options));
			if (Math.Abs(options.RotationDegrees) > 1e-9)
				throw new ArgumentException("Campaign transitions require rotation 0.", nameof(options));

			foreach (CampaignGate gate in gates)
			{
				sw.Write("\n{\n");
				sw.Write("\"classname\" \"trigger_changelevel\"\n");
				sw.Write($"\"model\" \"*{brushModel++}\"\n");
				sw.Write($"\"map\" \"{gate.TargetMap}\"\n");
				sw.Write($"\"landmark\" \"{gate.LandmarkName}\"\n");
				WriteBoxSolid(sw, gate.TriggerMin, gate.TriggerMax, TriggerMaterial, leadingNewline: false);
				brushCount++;
				planeDefinitions += 6;
				sw.Write("}\n");
				entityCount++;

				sw.Write("\n{\n");
				sw.Write("\"classname\" \"info_landmark\"\n");
				sw.Write($"\"targetname\" \"{gate.LandmarkName}\"\n");
				sw.Write($"\"origin\" \"{gate.LandmarkOrigin}\"\n");
				sw.Write("}\n");
				entityCount++;
			}
		}

		// The file is complete: drop brushes that another solid brush already covers. They are
		// invisible in the game, so this costs no detail but saves their brushes and planes.
		sections.Add(new ExportSection("campaign gates", sectionBrush, brushCount - sectionBrush, planeDefinitions - sectionPlanes, entityCount - sectionEntities));

		sw.Dispose();
		(int hiddenBrushes, int hiddenFaces, IReadOnlyList<MapBrush> removed, IReadOnlyDictionary<string, int> textures) = RemoveHiddenBrushes(path);
		MapStats stats = BuildStats(sections, removed, textures);
		return new MapExportResult(
			brushCount - hiddenBrushes,
			entityCount,
			planeDefinitions - hiddenFaces,
			discardedDegenerateParts,
			hiddenBrushes,
			stats);
	}

	/// <summary>Turns the section marks and the per-texture counts into one report.</summary>
	private static MapStats BuildStats(
		IReadOnlyList<ExportSection> sections,
		IReadOnlyList<MapBrush> removed,
		IReadOnlyDictionary<string, int> textures)
	{
		var stats = new MapStats();
		foreach (ExportSection section in sections)
		{
			int brushes = section.Brushes;
			int planes = section.Planes;
			foreach (MapBrush brush in removed)
			{
				if (brush.Ordinal < section.FirstBrush || brush.Ordinal >= section.FirstBrush + section.Brushes)
					continue;
				brushes--;
				planes -= brush.FaceCount;
			}

			stats.AddLayer(section.Name, brushes, planes, section.Entities);
		}

		stats.SetTextures(textures);
		return stats;
	}

	/// <summary>
	/// Removes world brushes that sit completely inside another solid brush, which includes
	/// exact duplicates (two tram stops from the same OSM node, a duplicated building part).
	/// Such a brush is never visible and adds nothing to collision, so dropping it changes no
	/// pixels.
	/// </summary>
	private static (int Brushes, int Faces, IReadOnlyList<MapBrush> Removed, IReadOnlyDictionary<string, int> Textures) RemoveHiddenBrushes(string path)
	{
		string[] lines = File.ReadAllLines(path);
		IReadOnlyList<MapBrush> brushes = MapBrushGeometry.ReadWorldBrushes(lines);
		if (brushes.Count < 2)
			return (0, 0, [], new Dictionary<string, int>(StringComparer.Ordinal));

		// Largest first: a brush can only be hidden by one at least as big. Kept brushes go
		// into a coarse grid on X/Z, so a candidate is only tested against brushes near it;
		// brushes that span many cells are rare and are all tested.
		var grid = new Dictionary<(int X, int Z), List<MapBrush>>();
		var wide = new List<MapBrush>();
		var hidden = new List<MapBrush>();
		var candidates = new List<MapBrush>();
		foreach (MapBrush brush in brushes.OrderByDescending(BoxVolume))
		{
			(int minX, int minZ, int maxX, int maxZ) = BrushCells(brush);
			bool small = ((long)maxX - minX + 1) * ((long)maxZ - minZ + 1) <= HiddenBrushMaxCells;
			candidates.Clear();
			candidates.AddRange(wide);
			if (small)
			{
				for (int x = minX; x <= maxX; x++)
					for (int z = minZ; z <= maxZ; z++)
						if (grid.TryGetValue((x, z), out List<MapBrush>? cell))
							candidates.AddRange(cell);
			}
			else
			{
				foreach (List<MapBrush> cell in grid.Values)
					candidates.AddRange(cell);
			}

			bool covered = false;
			candidates.Sort((left, right) => BoxVolume(right).CompareTo(BoxVolume(left)));
			foreach (MapBrush other in candidates)
			{
				if (BoxVolume(other) < BoxVolume(brush))
					break;
				if (!BoxContains(other, brush) || !BrushContains(other, brush))
					continue;
				covered = true;
				break;
			}

			if (covered)
			{
				hidden.Add(brush);
				continue;
			}

			if (!small)
			{
				wide.Add(brush);
				continue;
			}

			for (int x = minX; x <= maxX; x++)
			{
				for (int z = minZ; z <= maxZ; z++)
				{
					if (!grid.TryGetValue((x, z), out List<MapBrush>? cell))
					{
						cell = [];
						grid[(x, z)] = cell;
					}

					cell.Add(brush);
				}
			}
		}

		var textures = new Dictionary<string, int>(StringComparer.Ordinal);
		var hiddenOrdinals = hidden.Select(brush => brush.Ordinal).ToHashSet();
		foreach (MapBrush brush in brushes)
		{
			if (hiddenOrdinals.Contains(brush.Ordinal))
				continue;
			foreach (string texture in brush.FaceTextures)
				textures[texture] = textures.GetValueOrDefault(texture) + 1;
		}

		if (hidden.Count == 0)
			return (0, 0, [], textures);

		var skip = new bool[lines.Length];
		foreach (MapBrush brush in hidden)
			for (int i = brush.FirstLine; i <= brush.LastLine; i++)
				skip[i] = true;

		// Keep the exporter's LF newline style and BOM-less UTF-8 encoding.
		File.WriteAllText(path, string.Join('\n', lines.Where((_, index) => !skip[index])) + "\n", new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

		return (hidden.Count, hidden.Sum(brush => brush.FaceCount), hidden, textures);
	}

	/// <summary>Grid cells a brush covers on X/Z; brushes wider than a few cells skip the grid.</summary>
	private static (int MinX, int MinZ, int MaxX, int MaxZ) BrushCells(MapBrush brush) => (
		(int)Math.Floor(brush.Min.X / HiddenBrushCellUnits),
		(int)Math.Floor(brush.Min.Z / HiddenBrushCellUnits),
		(int)Math.Floor(brush.Max.X / HiddenBrushCellUnits),
		(int)Math.Floor(brush.Max.Z / HiddenBrushCellUnits));

	private static double BoxVolume(MapBrush brush) =>
		(brush.Max.X - brush.Min.X) * (brush.Max.Y - brush.Min.Y) * (brush.Max.Z - brush.Min.Z);

	private static bool BoxContains(MapBrush outer, MapBrush inner) =>
		inner.Min.X >= outer.Min.X - HiddenBrushEpsilon
		&& inner.Min.Y >= outer.Min.Y - HiddenBrushEpsilon
		&& inner.Min.Z >= outer.Min.Z - HiddenBrushEpsilon
		&& inner.Max.X <= outer.Max.X + HiddenBrushEpsilon
		&& inner.Max.Y <= outer.Max.Y + HiddenBrushEpsilon
		&& inner.Max.Z <= outer.Max.Z + HiddenBrushEpsilon;

	private static bool BrushContains(MapBrush outer, MapBrush inner)
	{
		foreach (Vec3 corner in inner.Vertices)
		{
			foreach ((Vec3 normal, double distance) in outer.Planes)
			{
				double side = (normal.X * corner.X) + (normal.Y * corner.Y) + (normal.Z * corner.Z) - distance;
				if (side > HiddenBrushEpsilon)
					return false;
			}
		}

		return true;
	}

	/// <summary>Validates an exported MAP file by reading it with Sledge.Formats.</summary>
	public static MapFile ReadWithSledge(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		using FileStream stream = File.OpenRead(path);
		return new QuakeMapFormat().Read(stream);
	}

	/// <summary>Counts parsed brush solids using Sledge.Formats.Map.</summary>
	public static int CountSledgeSolids(string path)
	{
		MapFile map = ReadWithSledge(path);
		return map.Worldspawn.FindAll().OfType<Solid>().Count();
	}

	private static List<Polygon> PrepareGoldSrcParts(Polygon part, double unitsPerMeter)
	{
		return PreparePrismParts(part, unitsPerMeter);
	}

	/// <summary>
	/// Snaps a footprint to the GoldSrc coordinate grid, removes duplicate and collinear
	/// vertices, and partitions the result into convex parts — re-cleaning every part
	/// produced by partitioning. Raw OSM polygons routinely carry collinear nodes along
	/// straight edges; left in place they produce adjacent coplanar side faces, which
	/// makes ZHLT CSG fail with "brush with coplanar faces". Parts that collapse below
	/// three vertices (or a negligible area) are dropped instead of emitted.
	/// </summary>
	private static List<Polygon> PreparePrismParts(Polygon source, double unitsPerMeter)
	{
		var result = new List<Polygon>();
		var pending = new Stack<Polygon>();
		pending.Push(source);
		int guard = 0;
		while (pending.Count > 0 && guard++ < 4096)
		{
			Polygon? cleaned = SimplifyGoldSrcPart(pending.Pop(), unitsPerMeter);
			if (cleaned is null)
				continue;

			if (cleaned.IsConvex())
			{
				if (HasSharpInteriorAngle(cleaned))
					continue;
				// GoldSrc hlbsp rejects a face with too many corners (ReadSurfs ...
				// > MAXPOINTS, seen on round buildings with > ~30 sides). A convex
				// polygon is exactly a fan of triangles, so split only the rare large
				// caps and keep every brush safely below the limit.
				if (cleaned.Count > MaximumConvexCorners)
				{
					Vec3 first = cleaned.At(0);
					for (int i = 1; i + 1 < cleaned.Count; i++)
						pending.Push(new Polygon(new[] { first, cleaned.At(i), cleaned.At(i + 1) }).EnsureCcw());
					continue;
				}
				result.Add(cleaned);
			}
			else
				foreach (Polygon subPart in ConvexPartitioner.Partition(cleaned))
					pending.Push(subPart);
		}

		return result;
	}

	/// <summary>True when any vertex has an interior angle under ~2 degrees (a sliver spike CSG rejects).</summary>
	private static bool HasSharpInteriorAngle(Polygon polygon)
	{
		for (int i = 0; i < polygon.Count; i++)
		{
			Vec3 current = polygon.At(i);
			double dot = Vec3.Dot(
				(polygon.At(i - 1) - current).Normalized(),
				(polygon.At(i + 1) - current).Normalized());
			if (dot > 0.99939)
				return true;
		}

		return false;
	}

	private static Polygon? SimplifyGoldSrcPart(Polygon part, double unitsPerMeter)
	{
		double gridUnits = Math.Min(MaximumCoordinateGridUnits, unitsPerMeter / ReferenceUnitsPerMeter);
		// ZHLT CSG merges planes whose normals match within ~0.01 per component
		// (roughly a degree) and then rejects the brush for coplanar faces. Shallow
		// vertices a few units off their neighbours' baseline therefore have to go,
		// even though they are geometrically meaningful: at typical edge lengths a
		// 1-degree kink is several units of altitude. 3 grid units is about 10 cm at
		// any export scale — well below OSM footprint accuracy, so this is invisible.
		double minimumWallAltitude = gridUnits * 3.0;
		var vertices = new List<Vec3>(part.Count);
		foreach (Vec3 vertex in part.Vertices)
		{
			Vec3 snappedVertex = new(
				SnapToGrid(vertex.X, unitsPerMeter, gridUnits),
				0,
				SnapToGrid(vertex.Z, unitsPerMeter, gridUnits));
			if (vertices.Count == 0 || Vec3.DistanceXZ(vertices[^1], snappedVertex) * unitsPerMeter > 1e-6)
				vertices.Add(snappedVertex);
		}

		if (vertices.Count > 1 && Vec3.DistanceXZ(vertices[0], vertices[^1]) * unitsPerMeter <= 1e-6)
			vertices.RemoveAt(vertices.Count - 1);

		bool removed;
		do
		{
			removed = false;
			for (int i = 0; i < vertices.Count && vertices.Count >= 3; i++)
			{
				Vec3 previous = vertices[(i - 1 + vertices.Count) % vertices.Count];
				Vec3 current = vertices[i];
				Vec3 next = vertices[(i + 1) % vertices.Count];
				double baselineLength = Vec3.DistanceXZ(previous, next) * unitsPerMeter;
				double altitude = baselineLength <= 1e-6
					? 0
					: Math.Abs(Geometry2D.Area(previous, current, next)) * unitsPerMeter * unitsPerMeter / baselineLength;
				// CSG plane merging is angle-based (normal components within ~0.01), so a
				// shallow kink on a long edge can be coplanar-flagged even at several units
				// of altitude. Drop near-straight vertices unless removing one would move
				// the outline by more than 2% of the baseline.
				double edgeDot = Vec3.Dot(
					(current - previous).Normalized(), (next - current).Normalized());
				bool shallowAngle = edgeDot > 0.9998 && altitude <= baselineLength * 0.02;
				// Sharp spike tips (interior angle under ~2 degrees) are the other
				// CSG-illegal shape; right-angle corners are never removed by altitude
				// alone, so thin rectangles (rails, barriers) stay rectangles.
				double interiorDot = Vec3.Dot(
					(previous - current).Normalized(), (next - current).Normalized());
				bool sharpTip = interiorDot > 0.99939 && altitude <= minimumWallAltitude;
				if (altitude <= minimumWallAltitude * 0.5 || shallowAngle || sharpTip)
				{
					vertices.RemoveAt(i);
					removed = true;
					break;
				}
			}
		}
		while (removed && vertices.Count >= 3);

		if (vertices.Count < 3)
			return null;

		Polygon simplified = new Polygon(vertices.ToArray()).EnsureCcw();
		return Math.Abs(simplified.SignedArea()) * unitsPerMeter * unitsPerMeter > minimumWallAltitude * minimumWallAltitude
			? simplified
			: null;
	}

	private static double SnapToGrid(double localMeters, double unitsPerMeter, double gridUnits)
	{
		double mapUnits = localMeters * unitsPerMeter;
		double snappedUnits = Math.Round(mapUnits / gridUnits, MidpointRounding.AwayFromZero) * gridUnits;
		return snappedUnits / unitsPerMeter;
	}

	/// <summary>Writes a pitched roof cap as a convex pyramid brush over one convex footprint part.</summary>
	private static void WriteRoofBrush(
		StreamWriter sw,
		Polygon part,
		double topMeters,
		double roofHeightMeters,
		string material,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions,
		RoofGeometry.RoofForm form = RoofGeometry.RoofForm.Pyramid,
		Vec3 ridgeAxis = default)
	{
		if (roofHeightMeters <= 0 || part.Count < 3)
			return;
		if (form == RoofGeometry.RoofForm.Ridge && part.Count == 4)
		{
			WriteRidgeBrush(sw, part, topMeters, roofHeightMeters, material, unitsPerMeter, ref brushCount, ref planeDefinitions, ridgeAxis);
			return;
		}
		if (form == RoofGeometry.RoofForm.Shed)
		{
			WriteShedBrush(sw, part, topMeters, roofHeightMeters, material, unitsPerMeter, ref brushCount, ref planeDefinitions, ridgeAxis);
			return;
		}
		if (form == RoofGeometry.RoofForm.Mansard)
		{
			WriteMansardBrush(sw, part, topMeters, roofHeightMeters, material, unitsPerMeter, ref brushCount, ref planeDefinitions);
			return;
		}

		var points = new Vec3[part.Count];
		for (int i = 0; i < part.Count; i++)
			points[i] = part.At(i);
		Vec3 apexLocal = RoofGeometry.Apex(points);
		Vec3 apex = ExportHelpers.ToMapCoordinates(apexLocal, topMeters + roofHeightMeters, unitsPerMeter);

		sw.Write("\n{\n");
		brushCount++;
		planeDefinitions += part.Count + 1;
		for (int j = 0; j < part.Count; j++)
		{
			Vec3 a = part.At(j + 1);
			Vec3 b = part.At(j);
			Vec3 v1 = ExportHelpers.ToMapCoordinates(a, topMeters, unitsPerMeter);
			Vec3 v2 = ExportHelpers.ToMapCoordinates(b, topMeters, unitsPerMeter);
			Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();
			WriteFace(sw, v1, v2, apex, material, uaxis, new Vec3(0, 0, -1));
		}
		double h = topMeters * unitsPerMeter;
		WriteFace(sw, new Vec3(0, 50, h), new Vec3(0, 0, h), new Vec3(50, 0, h), material, new Vec3(1, 0, 0), new Vec3(0, -1, 0));
		sw.Write("}\n");
	}

	/// <summary>
	/// Mansard roof: a convex frustum whose steep lower slope rises from the eave ring to
	/// an inset flat upper deck. The inset is 35 % of the footprint toward the centroid.
	/// </summary>
	private static void WriteMansardBrush(
		StreamWriter sw,
		Polygon part,
		double topMeters,
		double roofHeightMeters,
		string material,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions)
	{
		if (roofHeightMeters <= 0 || part.Count < 3)
			return;
		var points = new Vec3[part.Count];
		for (int i = 0; i < part.Count; i++)
			points[i] = part.At(i);
		Vec3[] topRing = RoofGeometry.Inset(points, 0.35);
		double apexHeight = topMeters + roofHeightMeters;

		sw.Write("\n{\n");
		brushCount++;
		planeDefinitions += part.Count + 1;
		for (int j = 0; j < part.Count; j++)
		{
			Vec3 a = part.At(j + 1);
			Vec3 b = part.At(j);
			Vec3 topA = topRing[(j + 1) % points.Length];
			Vec3 v1 = ExportHelpers.ToMapCoordinates(a, topMeters, unitsPerMeter);
			Vec3 v2 = ExportHelpers.ToMapCoordinates(b, topMeters, unitsPerMeter);
			Vec3 v3 = ExportHelpers.ToMapCoordinates(topA, apexHeight, unitsPerMeter);
			Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();
			WriteFace(sw, v1, v2, v3, material, uaxis, new Vec3(0, 0, -1));
		}
		double h = apexHeight * unitsPerMeter;
		WriteFace(sw, new Vec3(0, 50, h), new Vec3(0, 0, h), new Vec3(50, 0, h), material, new Vec3(1, 0, 0), new Vec3(0, -1, 0));
		sw.Write("}\n");
	}

	/// <summary>
	/// Gable roof: one convex brush whose top collapses to a ridge line. Handled for a
	/// quadrilateral footprint whose edges are parallel to the ridge axis (the common
	/// rectangular building); other footprints fall back to a pyramid cap.
	/// </summary>
	private static void WriteRidgeBrush(
		StreamWriter sw,
		Polygon part,
		double topMeters,
		double roofHeightMeters,
		string material,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions,
		Vec3 ridgeAxis)
	{
		if (part.Count != 4 || ridgeAxis.Length < 1e-9)
		{
			WritePyramidBrush(sw, part, topMeters, roofHeightMeters, material, unitsPerMeter, ref brushCount, ref planeDefinitions);
			return;
		}

		Vec3 axis = ridgeAxis.Normalized();
		// Pair the base edges: edges parallel to the ridge form the two slopes, the other two
		// become the gable ends. Ridge endpoints are the midpoints of the slope edges.
		int parallelEdge = -1;
		for (int j = 0; j < 4; j++)
		{
			Vec3 edge = part.At(j + 1) - part.At(j);
			double cross = Math.Abs(edge.X * axis.Z - edge.Z * axis.X);
			if (cross < 1e-6 && Math.Abs(edge.X) + Math.Abs(edge.Z) > 1e-6)
			{
				parallelEdge = j;
				break;
			}
		}
		if (parallelEdge < 0)
		{
			WritePyramidBrush(sw, part, topMeters, roofHeightMeters, material, unitsPerMeter, ref brushCount, ref planeDefinitions);
			return;
		}

		Vec3 e0a = part.At(parallelEdge);
		Vec3 e0b = part.At(parallelEdge + 1);
		Vec3 e1a = part.At(parallelEdge + 2);
		Vec3 e1b = part.At(parallelEdge + 3);
		Vec3 ridgeA = new((e0a.X + e0b.X) * 0.5, 0, (e0a.Z + e0b.Z) * 0.5);
		Vec3 ridgeB = new((e1a.X + e1b.X) * 0.5, 0, (e1a.Z + e1b.Z) * 0.5);
		Vec3 rA = ExportHelpers.ToMapCoordinates(ridgeA, topMeters + roofHeightMeters, unitsPerMeter);
		Vec3 rB = ExportHelpers.ToMapCoordinates(ridgeB, topMeters + roofHeightMeters, unitsPerMeter);
		Vec3 b0 = ExportHelpers.ToMapCoordinates(e0a, topMeters, unitsPerMeter);
		Vec3 b1 = ExportHelpers.ToMapCoordinates(e0b, topMeters, unitsPerMeter);
		Vec3 b2 = ExportHelpers.ToMapCoordinates(e1a, topMeters, unitsPerMeter);
		Vec3 b3 = ExportHelpers.ToMapCoordinates(e1b, topMeters, unitsPerMeter);

		sw.Write("\n{\n");
		brushCount++;
		planeDefinitions += 5;
		// Two sloped planes, one per base edge.
		WriteFace(sw, b0, rB, rA, material, Axis(b0, b1), new Vec3(0, 0, -1));
		WriteFace(sw, b2, rA, rB, material, Axis(b2, b3), new Vec3(0, 0, -1));
		// Gable ends: triangles from a base edge to the ridge point above it.
		WriteFace(sw, b1, b0, rA, material, Axis(b1, b0), new Vec3(0, 0, -1));
		WriteFace(sw, b3, b2, rB, material, Axis(b3, b2), new Vec3(0, 0, -1));
		// One bottom plane closes the brush; the four corners come from the side planes.
		WriteFace(sw, b0, b1, b2, material, Axis(b0, b1), new Vec3(0, 0, -1));
		sw.Write("}\n");
	}

	/// <summary>Shed roof: a single sloped plane rising from the lowest footprint edge to the highest.</summary>
	private static void WriteShedBrush(
		StreamWriter sw,
		Polygon part,
		double topMeters,
		double roofHeightMeters,
		string material,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions,
		Vec3 ridgeAxis)
	{
		Vec3 axis = ridgeAxis.Length > 1e-9 ? ridgeAxis.Normalized() : new Vec3(1, 0, 0);
		double min = double.PositiveInfinity, max = double.NegativeInfinity;
		for (int i = 0; i < part.Count; i++)
		{
			double projection = part.At(i).X * axis.X + part.At(i).Z * axis.Z;
			min = Math.Min(min, projection);
			max = Math.Max(max, projection);
		}
		if (max - min < 1e-6)
		{
			WritePyramidBrush(sw, part, topMeters, roofHeightMeters, material, unitsPerMeter, ref brushCount, ref planeDefinitions);
			return;
		}

		Vec3[] raised = new Vec3[part.Count];
		for (int i = 0; i < part.Count; i++)
		{
			Vec3 p = part.At(i);
			double t = (p.X * axis.X + p.Z * axis.Z - min) / (max - min);
			raised[i] = ExportHelpers.ToMapCoordinates(p, topMeters + roofHeightMeters * t, unitsPerMeter);
		}

		double floor = topMeters * unitsPerMeter;
		var baseVertices = new Vec3[part.Count];
		for (int i = 0; i < part.Count; i++)
			baseVertices[i] = new Vec3(raised[i].X, raised[i].Y, floor);
		int faces = 0;
		sw.Write("\n{\n");
		brushCount++;
		for (int j = 0; j < part.Count; j++)
		{
			int next = (j + 1) % part.Count;
			// The edge at the lowest side collapses onto the bottom plane, so it needs no wall.
			if (raised[j].Z <= floor + 1e-6 && raised[next].Z <= floor + 1e-6)
				continue;
			// Later vertex first so the three points stay clockwise from outside.
			Vec3 top = raised[j].Z > floor + 1e-6 ? raised[j] : raised[next];
			WriteFace(sw, baseVertices[next], baseVertices[j], top, material, Axis(baseVertices[next], baseVertices[j]), new Vec3(0, 0, -1));
			faces++;
		}
		// One sloped top plane through the raised ring, also wound clockwise from above.
		WriteFace(sw, raised[0], raised[part.Count - 1], raised[part.Count - 2], material, Axis(raised[0], raised[1]), new Vec3(0, 0, -1));
		faces++;
		// Bottom plane at the eave, closing the brush.
		WriteFace(sw, new Vec3(0, 50, floor), new Vec3(0, 0, floor), new Vec3(50, 0, floor), material, new Vec3(1, 0, 0), new Vec3(0, -1, 0));
		faces++;
		planeDefinitions += faces;
		sw.Write("}\n");
	}

	/// <summary>Original pyramidal cap: one convex brush from the footprint to a central apex.</summary>
	private static void WritePyramidBrush(
		StreamWriter sw,
		Polygon part,
		double topMeters,
		double roofHeightMeters,
		string material,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions)
	{
		var points = new Vec3[part.Count];
		for (int i = 0; i < part.Count; i++)
			points[i] = part.At(i);
		Vec3 apexLocal = RoofGeometry.Apex(points);
		Vec3 apex = ExportHelpers.ToMapCoordinates(apexLocal, topMeters + roofHeightMeters, unitsPerMeter);

		sw.Write("\n{\n");
		brushCount++;
		planeDefinitions += part.Count + 1;
		for (int j = 0; j < part.Count; j++)
		{
			Vec3 a = part.At(j + 1);
			Vec3 b = part.At(j);
			Vec3 v1 = ExportHelpers.ToMapCoordinates(a, topMeters, unitsPerMeter);
			Vec3 v2 = ExportHelpers.ToMapCoordinates(b, topMeters, unitsPerMeter);
			Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();
			WriteFace(sw, v1, v2, apex, material, uaxis, new Vec3(0, 0, -1));
		}
		double h = topMeters * unitsPerMeter;
		WriteFace(sw, new Vec3(0, 50, h), new Vec3(0, 0, h), new Vec3(50, 0, h), material, new Vec3(1, 0, 0), new Vec3(0, -1, 0));
		sw.Write("}\n");
	}

	private static Vec3 Axis(Vec3 a, Vec3 b)
	{
		double dx = b.X - a.X, dy = b.Y - a.Y;
		return dx * dx + dy * dy > 1e-12 ? new Vec3(dx, dy, 0).Normalized() : new Vec3(1, 0, 0);
	}

	private static void WriteFace(StreamWriter sw, Vec3 v1, Vec3 v2, Vec3 v3, string material, Vec3 uaxis, Vec3 vaxis)
	{
		(Vec3 u, Vec3 v) = TextureAxes(v1, v2, v3, uaxis, vaxis);
		sw.Write($"( {v1} ) ( {v2} ) ( {v3} ) {material} ");
		sw.Write($"{ExportHelpers.TextureAxis(u)} {ExportHelpers.TextureAxis(v)} 0 1.0 1.0\n");
	}

	/// <summary>
	/// Keeps the Valve 220 texture axes inside the face plane. The format projects the
	/// texture along the face normal, so a world-vertical V axis on a sloped face (tree
	/// trunks and crowns) would shear the texture. Gram-Schmidt against the face normal
	/// gives the closest in-plane orthonormal basis to the requested directions.
	/// </summary>
	private static (Vec3 U, Vec3 V) TextureAxes(Vec3 v1, Vec3 v2, Vec3 v3, Vec3 uHint, Vec3 vHint)
	{
		Vec3 normal = Vec3.Cross(v2 - v1, v3 - v1).Normalized();
		Vec3 u = uHint - (normal * Vec3.Dot(uHint, normal));
		if (u.Length < 1e-9)
			u = TangentTo(normal);
		u = u.Normalized();

		Vec3 v = vHint - (normal * Vec3.Dot(vHint, normal)) - (u * Vec3.Dot(vHint, u));
		if (v.Length < 1e-9)
			v = Vec3.Cross(normal, u);
		v = v.Normalized();

		return (u, v);
	}

	private static Vec3 TangentTo(Vec3 normal)
	{
		Vec3 reference = Math.Abs(normal.Z) < 0.9 ? new Vec3(0, 0, 1) : new Vec3(1, 0, 0);
		Vec3 tangent = Vec3.Cross(reference, normal);
		return tangent.Length > 1e-9 ? tangent.Normalized() : new Vec3(1, 0, 0);
	}

	/// <summary>
	/// True when a track needs a raised ballast bed. A street tram runs flush in the road
	/// surface, so its bed would only duplicate the road and cost a brush per segment.
	/// </summary>
	public static bool HasTrackBed(string? railwayType) =>
		!string.Equals(railwayType, "tram", StringComparison.OrdinalIgnoreCase);

	/// <summary>Brushes one railway segment costs: two rails, plus the bed when the track has one.</summary>
	public static int RailwayBrushCount(string? railwayType) => HasTrackBed(railwayType) ? 3 : 2;

	/// <summary>Writes an axis-aligned box as a six-sided GoldSrc brush using the established outward plane ordering.</summary>
	private static void WriteBoxSolid(StreamWriter sw, Vec3 bbmin, Vec3 bbmax, string material, bool leadingNewline = true)
	{
		if (leadingNewline)
			sw.Write("\n{\n");
		else
			sw.Write("{\n");
		WriteBoxFace(sw, new Vec3(bbmin.X, bbmax.Y, bbmax.Z), bbmax, new Vec3(bbmax.X, bbmin.Y, bbmax.Z), new Vec3(0, -1, 0), material);
		WriteBoxFace(sw, new Vec3(bbmin.X, bbmax.Y, bbmax.Z), new Vec3(bbmin.X, bbmin.Y, bbmax.Z), bbmin, new Vec3(0, 0, -1), material);
		WriteBoxFace(sw, new Vec3(bbmax.X, bbmax.Y, bbmin.Z), new Vec3(bbmax.X, bbmin.Y, bbmin.Z), new Vec3(bbmax.X, bbmin.Y, bbmax.Z), new Vec3(0, 0, -1), material);
		WriteBoxFace(sw, bbmax, new Vec3(bbmin.X, bbmax.Y, bbmax.Z), new Vec3(bbmin.X, bbmax.Y, bbmin.Z), new Vec3(0, 0, -1), material);
		WriteBoxFace(sw, new Vec3(bbmax.X, bbmin.Y, bbmin.Z), bbmin, new Vec3(bbmin.X, bbmin.Y, bbmax.Z), new Vec3(0, 0, -1), material);
		WriteBoxFace(sw, new Vec3(bbmax.X, bbmin.Y, bbmin.Z), new Vec3(bbmax.X, bbmax.Y, bbmin.Z), new Vec3(bbmin.X, bbmax.Y, bbmin.Z), new Vec3(-1, 0, 0), material);
		sw.Write("}\n");
	}

	private static void WriteBoxFace(StreamWriter sw, Vec3 v1, Vec3 v2, Vec3 v3, Vec3 vaxis, string material)
	{
		Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();
		WriteFace(sw, v1, v2, v3, material, uaxis, vaxis);
	}

	private static void ExportRoads(		StreamWriter sw,
		MapLayout layout,
		MapOptions options,
		TargetProfile profile,
		MaterialPalette palette,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions,
		ref int brushModel,
		ref int entityCount)
	{
		if (layout.Roads.Count == 0)
			return;

		foreach (PlacedRoad road in layout.Roads)
		{
			double sidewalkWidth = RealisticDimensions.SidewalkWidthFor(road.Source.HighwayType);
			double verticalOffset = road.IsTunnel
				? RealisticDimensions.TunnelRoadSurfaceDepthMeters - RealisticDimensions.RoadSurfaceHeightMeters
				: road.VerticalOffsetMeters;
			double roadHeight = RealisticDimensions.RoadSurfaceHeightMeters + verticalOffset;
			double bottomHeight = road.IsTunnel
				? roadHeight - RealisticDimensions.RoadThicknessMeters
				: RealisticDimensions.RoadBottomHeightMeters + verticalOffset;
			double sidewalkTop = road.IsTunnel
				? roadHeight
				: RealisticDimensions.SidewalkSurfaceFor(road.Source.Kerb) + verticalOffset;
			Vec3[] centerline = SimplifyCenterline(road.Centerline, CenterlineToleranceMeters(road.Width));
			double halfWidth = road.Width * 0.5;
			bool leftSidewalk = road.Source.HasSidewalkLeft;
			bool rightSidewalk = road.Source.HasSidewalkRight;

			// Create road segments as rectangular brushes along the centerline
			for (int i = 0; i < centerline.Length - 1; i++)
			{
				Vec3 a = centerline[i];
				Vec3 b = centerline[i + 1];

				// Follow the sampled ele profile; SimplifyCenterline may have dropped points,
				// so sample by position instead of trusting the original index.
				double groundDelta = 0;
				if (road.GroundProfileMeters.Count > 1)
				{
					groundDelta = (SampleProfile(road, a) + SampleProfile(road, b)) * 0.5;
				}

				Vec3 dir = new Vec3(b.X - a.X, 0, b.Z - a.Z);
				double len = Math.Sqrt(dir.X * dir.X + dir.Z * dir.Z);
				if (len * unitsPerMeter < 1.0)
					continue;

				dir = new Vec3(dir.X / len, 0, dir.Z / len);
				// Perpendicular vector (rotate 90 degrees CCW); positive offsets are the way's left side.
				Vec3 perp = new Vec3(-dir.Z, 0, dir.X);

				double segmentRoadHeight = (road.IsTunnel ? RealisticDimensions.TunnelRoadSurfaceDepthMeters : roadHeight) + groundDelta;
				double segmentBottomHeight = (road.IsTunnel
					? RealisticDimensions.TunnelRoadSurfaceDepthMeters - RealisticDimensions.RoadThicknessMeters
					: bottomHeight) + groundDelta;
				double segmentSidewalkTop = sidewalkTop + groundDelta;
				// Four corners of the road segment in local map metres
				Vec3 c1 = new(a.X + perp.X * halfWidth, 0, a.Z + perp.Z * halfWidth);
				Vec3 c2 = new(a.X - perp.X * halfWidth, 0, a.Z - perp.Z * halfWidth);
				Vec3 c3 = new(b.X - perp.X * halfWidth, 0, b.Z - perp.Z * halfWidth);
				Vec3 c4 = new(b.X + perp.X * halfWidth, 0, b.Z + perp.Z * halfWidth);
				Polygon corners = new Polygon(new[] { c1, c2, c3, c4 }).EnsureCcw();
				foreach (Polygon part in PreparePrismParts(corners, unitsPerMeter))
				{
					sw.Write("\n{\n");
					brushCount++;
					planeDefinitions += part.Count + 2;
					WriteConvexPrismFaces(sw, part, segmentRoadHeight, segmentBottomHeight, palette.Road, palette.Wall, palette.Ground, unitsPerMeter);
					sw.Write("}\n");
				}

				// Tunnel shell: a ceiling slab at headroom height plus two side walls, so
				// underground roads read as closed passages instead of open trenches.
				if (road.IsTunnel)
				{
					const double wallThickness = 0.3;
					double ceilingBottom = segmentRoadHeight + RealisticDimensions.TunnelHeadroomMeters;
					double ceilingTop = ceilingBottom + RealisticDimensions.RoadThicknessMeters;
					double outer = halfWidth + wallThickness;
					Polygon ceiling = new Polygon(new[]
					{
						new Vec3(a.X + perp.X * outer, 0, a.Z + perp.Z * outer),
						new Vec3(a.X - perp.X * outer, 0, a.Z - perp.Z * outer),
						new Vec3(b.X - perp.X * outer, 0, b.Z - perp.Z * outer),
						new Vec3(b.X + perp.X * outer, 0, b.Z + perp.Z * outer),
					}).EnsureCcw();
					foreach (Polygon part in PreparePrismParts(ceiling, unitsPerMeter))
					{
						sw.Write("\n{\n");
						brushCount++;
						planeDefinitions += part.Count + 2;
						WriteConvexPrismFaces(sw, part, ceilingTop, ceilingBottom, palette.Wall, palette.Wall, palette.Wall, unitsPerMeter);
						sw.Write("}\n");
					}
					WriteSidewalkSegment(sw, a, b, perp, halfWidth, outer, ceilingTop, segmentBottomHeight, palette, unitsPerMeter, ref brushCount, ref planeDefinitions);
					WriteSidewalkSegment(sw, a, b, perp, -outer, -halfWidth, ceilingTop, segmentBottomHeight, palette, unitsPerMeter, ref brushCount, ref planeDefinitions);
				}

				// Raised kerb-side sidewalk strips flank the carriageway above the road surface.
				if (!road.IsTunnel && leftSidewalk)
					WriteSidewalkSegment(sw, a, b, perp, halfWidth, halfWidth + sidewalkWidth, segmentSidewalkTop, segmentBottomHeight, palette, unitsPerMeter, ref brushCount, ref planeDefinitions);
				if (!road.IsTunnel && rightSidewalk)
					WriteSidewalkSegment(sw, a, b, perp, -halfWidth - sidewalkWidth, -halfWidth, segmentSidewalkTop, segmentBottomHeight, palette, unitsPerMeter, ref brushCount, ref planeDefinitions);
			}
		}

		// Junction pads cover the seam where two carriageways overlap.
		foreach (RoadJunction junction in RoadJunctions.Find(layout.Roads))
		{
			PlacedRoad? first = layout.Roads.FirstOrDefault(r => (int)r.Source.Id == junction.RoadAId);
			double ground = first is not null && first.GroundProfileMeters.Count > 1
				? SampleProfile(first, new Vec3(junction.X, 0, junction.Z))
				: 0;
			double top = RealisticDimensions.RoadSurfaceHeightMeters + 0.03 + ground;
			double bottom = top - RealisticDimensions.RoadThicknessMeters;
			Polygon pad = RegularPolygon(junction.X, junction.Z, junction.RadiusMeters, 8);
			foreach (Polygon part in PreparePrismParts(pad, unitsPerMeter))
			{
				sw.Write("\n{\n");
				brushCount++;
				planeDefinitions += part.Count + 2;
				WriteConvexPrismFaces(sw, part, top, bottom, palette.Road, palette.Wall, palette.Ground, unitsPerMeter);
				sw.Write("}\n");
			}
		}
	}

	private static Polygon RegularPolygon(double x, double z, double radius, int sides)
	{
		var vertices = new Vec3[sides];
		for (int i = 0; i < sides; i++)
		{
			double angle = 2 * Math.PI * i / sides;
			vertices[i] = new Vec3(x + radius * Math.Cos(angle), 0, z + radius * Math.Sin(angle));
		}
		return new Polygon(vertices).EnsureCcw();
	}

	/// <summary>
	/// Finds the profile entry nearest to a simplified centreline point; MapExporter drops
	/// collinear nodes before meshing, so index no longer lines up with the raw profile.
	/// </summary>
	private static double SampleProfile(PlacedRoad road, Vec3 point)
	{
		IReadOnlyList<double> profile = road.GroundProfileMeters;
		if (profile.Count == 0)
			return 0;
		if (profile.Count == 1)
			return profile[0];
		int nearest = 0;
		double best = double.PositiveInfinity;
		for (int i = 0; i < road.Centerline.Length && i < profile.Count; i++)
		{
			Vec3 candidate = road.Centerline[i];
			double dx = candidate.X - point.X;
			double dz = candidate.Z - point.Z;
			double distance = dx * dx + dz * dz;
			if (distance < best)
			{
				best = distance;
				nearest = i;
			}
		}
		return profile[nearest];
	}

	/// <summary>Writes one raised sidewalk prism between two lateral offsets alongside a road segment.</summary>
	private static void WriteSidewalkSegment(
		StreamWriter sw,
		Vec3 a,
		Vec3 b,
		Vec3 perp,
		double innerOffset,
		double outerOffset,
		double topHeight,
		double bottomHeight,
		MaterialPalette palette,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions)
	{
		Vec3 c1 = new(a.X + perp.X * innerOffset, 0, a.Z + perp.Z * innerOffset);
		Vec3 c2 = new(a.X + perp.X * outerOffset, 0, a.Z + perp.Z * outerOffset);
		Vec3 c3 = new(b.X + perp.X * outerOffset, 0, b.Z + perp.Z * outerOffset);
		Vec3 c4 = new(b.X + perp.X * innerOffset, 0, b.Z + perp.Z * innerOffset);
		Polygon corners = new Polygon(new[] { c1, c2, c3, c4 }).EnsureCcw();
		foreach (Polygon part in PreparePrismParts(corners, unitsPerMeter))
		{
			sw.Write("\n{\n");
			brushCount++;
			planeDefinitions += part.Count + 2;
			WriteConvexPrismFaces(sw, part, topHeight, bottomHeight, palette.Route, palette.Wall, palette.Ground, unitsPerMeter);
			sw.Write("}\n");
		}
	}

	private static void WriteConvexPrismFaces(
		StreamWriter sw,
		Polygon polygon,
		double topHeight,
		double bottomHeight,
		string topMaterial,
		string sideMaterial,
		string bottomMaterial,
		double unitsPerMeter)
	{
		if (polygon.Count < 3)
			return;

		// Local footprints are CCW in X/Z, but the exported Hammer Y axis points north.
		// Reverse the traversal so every prism face keeps the same outward orientation
		// the axis-aligned box writer uses.
		polygon = polygon.Reversed();

		// Top face - single plane using first three vertices
		Vec3 top0 = ExportHelpers.ToMapCoordinates(polygon.At(0), topHeight, unitsPerMeter);
		Vec3 top1 = ExportHelpers.ToMapCoordinates(polygon.At(1), topHeight, unitsPerMeter);
		Vec3 top2 = ExportHelpers.ToMapCoordinates(polygon.At(2), topHeight, unitsPerMeter);
		WriteFace(sw, top0, top1, top2, topMaterial, new Vec3(1, 0, 0), new Vec3(0, -1, 0));

		// Bottom face - single plane (reversed winding for correct normal)
		Vec3 bottom0 = ExportHelpers.ToMapCoordinates(polygon.At(0), bottomHeight, unitsPerMeter);
		Vec3 bottom1 = ExportHelpers.ToMapCoordinates(polygon.At(2), bottomHeight, unitsPerMeter);
		Vec3 bottom2 = ExportHelpers.ToMapCoordinates(polygon.At(1), bottomHeight, unitsPerMeter);
		WriteFace(sw, bottom0, bottom1, bottom2, bottomMaterial, new Vec3(1, 0, 0), new Vec3(0, 1, 0));

		// Side faces - one per edge
		for (int i = 0; i < polygon.Count; i++)
		{
			Vec3 a = polygon.At(i);
			Vec3 b = polygon.At(i + 1);
			Vec3 v1 = ExportHelpers.ToMapCoordinates(a, bottomHeight, unitsPerMeter);
			Vec3 v2 = ExportHelpers.ToMapCoordinates(b, bottomHeight, unitsPerMeter);
			Vec3 v3 = ExportHelpers.ToMapCoordinates(b, topHeight, unitsPerMeter);
			Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();
			WriteFace(sw, v1, v2, v3, sideMaterial, uaxis, new Vec3(0, 0, -1));
		}
	}

	private static void ExportVegetation(
		StreamWriter sw,
		MapLayout layout,
		MapOptions options,
		TargetProfile profile,
		MaterialPalette palette,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions,
		ref int brushModel,
		ref int entityCount)
	{
		if (layout.Vegetation.Count == 0)
			return;

		foreach (PlacedVegetation veg in layout.Vegetation)
		{
			switch (veg.Type)
			{
				case VegetationType.Tree:
					// Export individual tree as a point entity (func_detail brush or info_target for model)
					// For GoldSrc, create a simple tree brush
					ExportTreeBrush(sw, veg, palette, unitsPerMeter, ref brushCount, ref planeDefinitions);
					break;

				case VegetationType.Forest:
				case VegetationType.Wood:
					// Export forest as textured ground patch
					if (veg.Footprint != null)
						ExportForestPatch(sw, veg, palette, unitsPerMeter, palette.Ground, palette.Wall, ref brushCount, ref planeDefinitions);
					break;

				case VegetationType.Grass:
				case VegetationType.Meadow:
					// Export grass as ground material override
					if (veg.Footprint != null)
						ExportGrassPatch(sw, veg, palette, unitsPerMeter, ref brushCount, ref planeDefinitions);
					break;

				case VegetationType.Scrub:
				case VegetationType.Heath:
					// Export as low vegetation patch
					if (veg.Footprint != null)
						ExportScrubPatch(sw, veg, palette, unitsPerMeter, ref brushCount, ref planeDefinitions);
					break;
			}
		}
	}

	private static void ExportTreeBrush(
		StreamWriter sw,
		PlacedVegetation veg,
		MaterialPalette palette,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions)
	{
		double height = RealisticDimensions.TreeHeightMeters(veg.Source.Height);
		const int sides = 8;
		double trunkHeight = height * RealisticDimensions.TreeTrunkHeightFraction;
		double trunkRadius = RealisticDimensions.TreeTrunkRadiusMeters(height);
		Vec3 pos = veg.Position;

		// Tapered octagonal trunk instead of a square box. Sub-unit radii collapse
		// into degenerate faces after coordinate rounding, so skip the brush then.
		if (trunkRadius * unitsPerMeter >= 1.0)
		{
			sw.Write("\n{\n");
			brushCount++;
			planeDefinitions += sides + 2;
			WriteConvexFrustumFaces(
				sw,
				RegularPolygon(pos, trunkRadius, sides),
				RegularPolygon(pos, trunkRadius * 0.65, sides),
				0,
				trunkHeight,
				palette.TreeTrunk,
				palette.TreeTrunk,
				palette.TreeTrunk,
				unitsPerMeter);
			sw.Write("}\n");
		}

		// A tapering crown reads as a tree and avoids the "stack of boxes" silhouette
		// that plain axis-aligned brushes produce. The OBJ exporter draws the same crown.
		RealisticDimensions.TreeCrown crown = RealisticDimensions.TreeCrownFor(height);
		if (crown.TopRadiusMeters * unitsPerMeter < 1.0)
			return;

		sw.Write("\n{\n");
		brushCount++;
		planeDefinitions += sides + 2;
		WriteConvexFrustumFaces(
			sw,
			RegularPolygon(pos, crown.BottomRadiusMeters, sides),
			RegularPolygon(pos, crown.TopRadiusMeters, sides),
			crown.BottomMeters,
			crown.TopMeters,
			palette.TreeCanopy,
			palette.TreeCanopy,
			palette.TreeCanopy,
			unitsPerMeter);
		sw.Write("}\n");
	}

	/// <summary>Builds a regular polygon in the X/Z plane, counter-clockwise.</summary>
	private static Polygon RegularPolygon(Vec3 center, double radius, int sides)
	{
		var vertices = new Vec3[sides];
		for (int i = 0; i < sides; i++)
		{
			double angle = 2.0 * Math.PI * i / sides;
			vertices[i] = new Vec3(center.X + Math.Cos(angle) * radius, 0, center.Z + Math.Sin(angle) * radius);
		}

		return new Polygon(vertices).EnsureCcw();
	}

	/// <summary>Writes a convex frustum between two matching polygons at different heights.</summary>
	private static void WriteConvexFrustumFaces(
		StreamWriter sw,
		Polygon bottomPolygon,
		Polygon topPolygon,
		double bottomHeight,
		double topHeight,
		string topMaterial,
		string sideMaterial,
		string bottomMaterial,
		double unitsPerMeter)
	{
		int sides = bottomPolygon.Count;
		if (sides < 3 || topPolygon.Count != sides)
			return;

		// Same handedness adjustment as WriteConvexPrismFaces: reverse both rings so the
		// frustum top, bottom and side planes point outward in Hammer coordinates.
		bottomPolygon = bottomPolygon.Reversed();
		topPolygon = topPolygon.Reversed();
		Vec3 top0 = ExportHelpers.ToMapCoordinates(topPolygon.At(0), topHeight, unitsPerMeter);
		Vec3 top1 = ExportHelpers.ToMapCoordinates(topPolygon.At(1), topHeight, unitsPerMeter);
		Vec3 top2 = ExportHelpers.ToMapCoordinates(topPolygon.At(2), topHeight, unitsPerMeter);
		WriteFace(sw, top0, top1, top2, topMaterial, new Vec3(1, 0, 0), new Vec3(0, -1, 0));

		Vec3 bottom0 = ExportHelpers.ToMapCoordinates(bottomPolygon.At(0), bottomHeight, unitsPerMeter);
		Vec3 bottom1 = ExportHelpers.ToMapCoordinates(bottomPolygon.At(2), bottomHeight, unitsPerMeter);
		Vec3 bottom2 = ExportHelpers.ToMapCoordinates(bottomPolygon.At(1), bottomHeight, unitsPerMeter);
		WriteFace(sw, bottom0, bottom1, bottom2, bottomMaterial, new Vec3(1, 0, 0), new Vec3(0, 1, 0));

		for (int i = 0; i < sides; i++)
		{
			Vec3 a = bottomPolygon.At(i);
			Vec3 b = bottomPolygon.At(i + 1);
			Vec3 v1 = ExportHelpers.ToMapCoordinates(a, bottomHeight, unitsPerMeter);
			Vec3 v2 = ExportHelpers.ToMapCoordinates(b, bottomHeight, unitsPerMeter);
			Vec3 v3 = ExportHelpers.ToMapCoordinates(topPolygon.At(i + 1), topHeight, unitsPerMeter);
			Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();
			WriteFace(sw, v1, v2, v3, sideMaterial, uaxis, new Vec3(0, 0, -1));
		}
	}

	/// <summary>Writes a convex footprint as a prism brush (partitioning non-convex footprints).</summary>
	private static int WritePrismFootprint(
		StreamWriter sw,
		Polygon footprint,
		double bottomHeight,
		double topHeight,
		string topMaterial,
		string sideMaterial,
		string bottomMaterial,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions)
	{
		IReadOnlyList<Polygon> parts = PreparePrismParts(footprint.EnsureCcw(), unitsPerMeter);
		int written = 0;
		foreach (Polygon part in parts)
		{
			sw.Write("\n{\n");
			brushCount++;
			planeDefinitions += part.Count + 2;
			WriteConvexPrismFaces(sw, part, topHeight, bottomHeight, topMaterial, sideMaterial, bottomMaterial, unitsPerMeter);
			sw.Write("}\n");
			written++;
		}
		return written;
	}

	/// <summary>Four corners of a ribbon segment, optionally offset laterally from the centreline.</summary>
	private static Polygon RibbonCorners(Vec3 a, Vec3 b, double halfWidth, double lateralOffset)
	{
		Vec3 dir = new Vec3(b.X - a.X, 0, b.Z - a.Z);
		double len = Math.Sqrt(dir.X * dir.X + dir.Z * dir.Z);
		if (len < 1e-6)
			return new Polygon(new[] { a, a, b, b });
		dir = new Vec3(dir.X / len, 0, dir.Z / len);
		Vec3 perp = new Vec3(-dir.Z, 0, dir.X);
		Vec3 Offset(Vec3 p, double amount) => new(p.X + perp.X * amount, 0, p.Z + perp.Z * amount);
		return new Polygon(new[]
		{
			Offset(a, lateralOffset + halfWidth),
			Offset(a, lateralOffset - halfWidth),
			Offset(b, lateralOffset - halfWidth),
			Offset(b, lateralOffset + halfWidth)
		}).EnsureCcw();
	}

	/// <summary>
	/// Drops centreline points that lie within <paramref name="toleranceMeters"/> of the
	/// chord (Douglas–Peucker in the X/Z plane) and points closer than 5 cm to a kept
	/// neighbour. Sharp corners survive because they miss the chord. A closed loop keeps its
	/// repeated first/last point, so the ring stays closed; a degenerate chord (first point
	/// equal to last) splits at the point farthest from it.
	/// </summary>
	public static Vec3[] SimplifyCenterline(Vec3[] points, double toleranceMeters)
	{
		if (points.Length < 3)
			return points;

		var keep = new bool[points.Length];
		keep[0] = true;
		keep[^1] = true;
		var pending = new Stack<(int First, int Last)>();
		pending.Push((0, points.Length - 1));
		while (pending.Count > 0)
		{
			(int first, int last) = pending.Pop();
			if (last <= first + 1)
				continue;

			double worst = 0;
			int worstIndex = -1;
			for (int i = first + 1; i < last; i++)
			{
				double distance = DistanceToSegmentXZ(points[i], points[first], points[last]);
				if (distance > worst)
				{
					worst = distance;
					worstIndex = i;
				}
			}

			if (worstIndex < 0 || worst <= toleranceMeters)
				continue;

			keep[worstIndex] = true;
			pending.Push((first, worstIndex));
			pending.Push((worstIndex, last));
		}

		// A kept point that lands within 5 cm of the previous kept point would only make a
		// zero-length segment, which exports as a brush with no width. The last point stays
		// so an open line keeps its end and a closed ring keeps its closing point.
		var simplified = new List<Vec3>(points.Length);
		for (int i = 0; i < points.Length; i++)
		{
			if (!keep[i])
				continue;
			bool isLast = i == points.Length - 1;
			if (!isLast && simplified.Count > 0 && Vec3.DistanceXZ(simplified[^1], points[i]) < MinimumSegmentMeters)
				continue;
			simplified.Add(points[i]);
		}

		return simplified.ToArray();
	}

	/// <summary>Distance from a point to the segment a-b in the X/Z plane, in local metres.</summary>
	private static double DistanceToSegmentXZ(Vec3 point, Vec3 a, Vec3 b)
	{
		double dx = b.X - a.X;
		double dz = b.Z - a.Z;
		double lengthSquared = (dx * dx) + (dz * dz);
		if (lengthSquared <= 1e-12)
			return Vec3.DistanceXZ(point, a);

		double t = (((point.X - a.X) * dx) + ((point.Z - a.Z) * dz)) / lengthSquared;
		t = Math.Clamp(t, 0, 1);
		double px = a.X + (dx * t);
		double pz = a.Z + (dz * t);
		double ox = point.X - px;
		double oz = point.Z - pz;
		return Math.Sqrt((ox * ox) + (oz * oz));
	}

	/// <summary>Writes a ribbon along a centreline as a sequence of prism brushes.</summary>
	private static void WriteRibbon(
		StreamWriter sw,
		Vec3[] centerline,
		double width,
		double lateralOffset,
		double bottomHeight,
		double topHeight,
		string topMaterial,
		string sideMaterial,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions,
		IReadOnlyList<double>? groundProfile = null)
	{
		if (centerline.Length < 2 || width <= 0)
			return;
		Vec3[] original = centerline;
		centerline = SimplifyCenterline(centerline, CenterlineToleranceMeters(width));
		double halfWidth = width * 0.5;
		for (int i = 0; i < centerline.Length - 1; i++)
		{
			Polygon corners = RibbonCorners(centerline[i], centerline[i + 1], halfWidth, lateralOffset);
			double ground = groundProfile is { Count: > 1 }
				? (NearestProfile(original, groundProfile, centerline[i]) + NearestProfile(original, groundProfile, centerline[i + 1])) * 0.5
				: 0;
			foreach (Polygon part in PreparePrismParts(corners, unitsPerMeter))
			{
				sw.Write("\n{\n");
				brushCount++;
				planeDefinitions += part.Count + 2;
				WriteConvexPrismFaces(sw, part, topHeight + ground, bottomHeight + ground, topMaterial, sideMaterial, sideMaterial, unitsPerMeter);
				sw.Write("}\n");
			}
		}
	}

	/// <summary>Ground height at the point of <paramref name="source"/> nearest to <paramref name="probe"/>.</summary>
	private static double NearestProfile(Vec3[] source, IReadOnlyList<double> profile, Vec3 probe)
	{
		int nearest = 0;
		double best = double.PositiveInfinity;
		for (int i = 0; i < source.Length && i < profile.Count; i++)
		{
			double dx = source[i].X - probe.X;
			double dz = source[i].Z - probe.Z;
			double distance = dx * dx + dz * dz;
			if (distance < best)
			{
				best = distance;
				nearest = i;
			}
		}
		return profile[nearest];
	}

	/// <summary>Writes a box brush centred on a local-metre position, optionally yawed in the X/Z plane.</summary>
	private static void WriteLocalBox(
		StreamWriter sw,
		Vec3 center,
		double bottomMeters,
		double sizeXMeters,
		double sizeZMeters,
		double heightMeters,
		string material,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions,
		double yawRadians = 0)
	{
		if (Math.Abs(yawRadians) > 1e-9)
		{
			double hx = sizeXMeters * 0.5;
			double hz = sizeZMeters * 0.5;
			double cos = Math.Cos(yawRadians);
			double sin = Math.Sin(yawRadians);
			Vec3 Corner(double x, double z) => new(center.X + x * cos - z * sin, center.Y + bottomMeters, center.Z + x * sin + z * cos);
			Polygon corners = new Polygon(new[]
			{
				Corner(hx, hz), Corner(-hx, hz), Corner(-hx, -hz), Corner(hx, -hz)
			}).EnsureCcw();
			sw.Write("\n{\n");
			WriteConvexPrismFaces(sw, corners, center.Y + bottomMeters + heightMeters, center.Y + bottomMeters, material, material, material, unitsPerMeter);
			sw.Write("}\n");
			brushCount++;
			planeDefinitions += 6;
			return;
		}

		Vec3 mapCenter = ExportHelpers.ToMapCoordinates(center, 0, unitsPerMeter);
		double baseMeters = center.Y + bottomMeters;
		double sx = sizeXMeters * unitsPerMeter * 0.5;
		double sy = sizeZMeters * unitsPerMeter * 0.5;
		var bbmin = new Vec3(mapCenter.X - sx, mapCenter.Y - sy, baseMeters * unitsPerMeter);
		var bbmax = new Vec3(mapCenter.X + sx, mapCenter.Y + sy, (baseMeters + heightMeters) * unitsPerMeter);
		WriteBoxSolid(sw, bbmin, bbmax, material);
		brushCount++;
		planeDefinitions += 6;
	}

	/// <summary>Exports the newer import layers as world brushes inside worldspawn.</summary>
	private static void ExportLayerFeatures(
		StreamWriter sw,
		MapLayout layout,
		MaterialPalette palette,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions,
		List<ExportSection> sections)
	{
		int sb = 0, sp = 0;
		sb = brushCount;
		sp = planeDefinitions;
		// Water bodies: polygons and linear ribbons slightly below road level.
		foreach (PlacedWaterBody water in layout.WaterBodies)
		{
			// GoldSrc gives a brush the WATER content only when every face uses a water
			// texture; mixing a solid texture causes CSG "mixed face contents".
			if (water.Footprint is not null)
				WritePrismFootprint(sw, water.Footprint, water.GroundHeightMeters - 0.2, water.SurfaceHeightMeters, palette.Water, palette.Water, palette.Water, unitsPerMeter, ref brushCount, ref planeDefinitions);
			if (water.Centerline is not null)
				WriteRibbon(sw, water.Centerline, water.Width, 0, -0.2, 0.02, palette.Water, palette.Water, unitsPerMeter, ref brushCount, ref planeDefinitions, water.GroundProfileMeters);
		}

		sections.Add(new ExportSection("water", sb, brushCount - sb, planeDefinitions - sp, 0));

		sb = brushCount;
		sp = planeDefinitions;
		// Landuse ground patches. Parks, lawns and pitches are grass; parking is asphalt.
		foreach (PlacedLanduse area in layout.Landuse)
		{
			string topMaterial = area.Source.IsGrassSurface ? palette.Grass
				: area.Source.IsPavedSurface ? palette.Road
				: palette.Ground;
			string sideMaterial = area.Source.IsGrassSurface ? palette.Ground : palette.Wall;
			WritePrismFootprint(sw, area.Footprint, area.GroundHeightMeters - 0.05, 0.04, topMaterial, sideMaterial, palette.Ground, unitsPerMeter, ref brushCount, ref planeDefinitions);
		}

		sections.Add(new ExportSection("landuse", sb, brushCount - sb, planeDefinitions - sp, 0));

		sb = brushCount;
		sp = planeDefinitions;
		// Railways: two steel rails, plus a ballast bed everywhere except a street tram.
		foreach (PlacedRailway railway in layout.Railways)
		{
			double halfGauge = railway.GaugeMeters * 0.5;
			if (HasTrackBed(railway.Source.RailwayType))
				WriteRibbon(sw, railway.Centerline, RealisticDimensions.RailwayBallastWidthMeters(railway.GaugeMeters, railway.Source.RailwayType), 0, -0.14, 0.06, palette.RailBed, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, railway.GroundProfileMeters);
			// Reference: rail Р65 height 0.18 m above ballast top (0.06 m).
			WriteRibbon(sw, railway.Centerline, 0.12, halfGauge, 0.06, 0.24, palette.RailSteel, palette.RailSteel, unitsPerMeter, ref brushCount, ref planeDefinitions, railway.GroundProfileMeters);
			WriteRibbon(sw, railway.Centerline, 0.12, -halfGauge, 0.06, 0.24, palette.RailSteel, palette.RailSteel, unitsPerMeter, ref brushCount, ref planeDefinitions, railway.GroundProfileMeters);
		}

		sections.Add(new ExportSection("railways", sb, brushCount - sb, planeDefinitions - sp, 0));

		sb = brushCount;
		sp = planeDefinitions;
		// Barriers as low walls.
		foreach (PlacedBarrier barrier in layout.Barriers)
			WriteRibbon(sw, barrier.Centerline, 0.3, 0, 0, barrier.HeightMeters, palette.Fence, palette.Fence, unitsPerMeter, ref brushCount, ref planeDefinitions, barrier.GroundProfileMeters);

		sections.Add(new ExportSection("barriers", sb, brushCount - sb, planeDefinitions - sp, 0));

		sb = brushCount;
		sp = planeDefinitions;
		// Power lines as suspended ribbons.
		foreach (PlacedPowerLine line in layout.PowerLines)
			WriteRibbon(sw, line.Centerline, 0.08, 0, line.HeightMeters - 0.08, line.HeightMeters, palette.Roof, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, line.GroundProfileMeters);

		sections.Add(new ExportSection("power lines", sb, brushCount - sb, planeDefinitions - sp, 0));

		sb = brushCount;
		sp = planeDefinitions;
		// Boundaries as low marker walls.
		foreach (PlacedBoundary boundary in layout.Boundaries)
			// Administrative boundaries are painted lines on the ground, not walls.
			WriteRibbon(sw, boundary.Centerline, 0.35, 0, -0.03, 0.03, palette.Fence, palette.Fence, unitsPerMeter, ref brushCount, ref planeDefinitions);

		sections.Add(new ExportSection("boundaries", sb, brushCount - sb, planeDefinitions - sp, 0));

		sb = brushCount;
		sp = planeDefinitions;
		// Routes as coloured ribbons above the roads they follow.
		foreach (PlacedRoute route in layout.Routes)
			foreach (Vec3[] segment in route.Segments)
				WriteRibbon(sw, segment, 1.2, 0, 0.12, 0.2, palette.Route, palette.Route, unitsPerMeter, ref brushCount, ref planeDefinitions);

		sections.Add(new ExportSection("routes", sb, brushCount - sb, planeDefinitions - sp, 0));

		sb = brushCount;
		sp = planeDefinitions;
		// Indoor passages: floor slab, two side walls and a ceiling slab (a real enclosed corridor).
		foreach (PlacedIndoorPassage passage in layout.IndoorPassages)
		{
			WriteRibbon(sw, passage.Centerline, passage.WidthMeters, 0, -0.05, 0.06, palette.Ceiling, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions);
			double half = passage.WidthMeters * 0.5;
			WriteRibbon(sw, passage.Centerline, 0.24, half, 0, 2.8, palette.Wall, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions);
			WriteRibbon(sw, passage.Centerline, 0.24, -half, 0, 2.8, palette.Wall, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions);
			// Bottom material is the visible corridor ceiling; top material is the slab's upper side.
			WriteRibbon(sw, passage.Centerline, passage.WidthMeters + 0.24, 0, 2.8, 3.0, palette.Wall, palette.Ceiling, unitsPerMeter, ref brushCount, ref planeDefinitions);
		}

		sections.Add(new ExportSection("indoor", sb, brushCount - sb, planeDefinitions - sp, 0));

		sb = brushCount;
		sp = planeDefinitions;
		// Indoor areas as floor patches at their level.
		foreach (PlacedIndoorArea area in layout.IndoorAreas)
			WritePrismFootprint(sw, area.Footprint, area.LevelMeters - 0.1, area.LevelMeters + 0.06, palette.Ceiling, palette.Wall, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions);

		sections.Add(new ExportSection("indoor areas", sb, brushCount - sb, planeDefinitions - sp, 0));

		sb = brushCount;
		sp = planeDefinitions;
		// Point features as small prop brushes.
		foreach (PlacedPoint point in layout.Points)
		{
			double? direction = ResolvePointDirection(point, layout);
			ExportPointProp(sw, point.Source, point.Position with { Y = point.GroundHeightMeters }, direction, palette, unitsPerMeter, ref brushCount, ref planeDefinitions);
		}

		foreach (PlacedRestriction restriction in layout.Restrictions)
			ExportSignPost(sw, restriction.Position with { Y = restriction.GroundHeightMeters }, palette, unitsPerMeter, ref brushCount, ref planeDefinitions);

		sections.Add(new ExportSection("points", sb, brushCount - sb, planeDefinitions - sp, 0));
	}

	private static void ExportSignPost(
		StreamWriter sw,
		Vec3 position,
		MaterialPalette palette,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions,
		double yawRadians = 0)
	{
		// Reference: sign pole 3.5 m, sign bottom edge 2.2 m above road, type II plate 0.7 m.
		WriteLocalBox(sw, position, 0, 0.12, 0.12, 3.5, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, yawRadians);
		WriteLocalBox(sw, position, 2.2, 0.7, 0.08, 0.7, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, yawRadians);
	}

	/// <summary>
	/// Point-prop yaw in local map metres (X = east, Z = north): explicit compass direction first,
	/// otherwise the tangent of the nearest road, railway or barrier within 30 m.
	/// </summary>
	internal static double? ResolvePointDirection(PlacedPoint point, MapLayout layout)
	{
		if (TryParseCompassDirection(point.Source.Direction, out double angle))
			return angle;

		double bestDistanceSquared = 30.0 * 30.0;
		double? bestAngle = null;
		void Consider(Vec3[] line)
		{
			for (int i = 0; i < line.Length - 1; i++)
			{
				Vec3 a = line[i];
				Vec3 b = line[i + 1];
				double dx = b.X - a.X;
				double dz = b.Z - a.Z;
				double lengthSquared = dx * dx + dz * dz;
				if (lengthSquared <= 1e-12)
					continue;
				double t = Math.Clamp(((point.Position.X - a.X) * dx + (point.Position.Z - a.Z) * dz) / lengthSquared, 0, 1);
				double px = a.X + dx * t;
				double pz = a.Z + dz * t;
				double ox = point.Position.X - px;
				double oz = point.Position.Z - pz;
				double distanceSquared = ox * ox + oz * oz;
				if (distanceSquared > bestDistanceSquared)
					continue;
				bestDistanceSquared = distanceSquared;
				bestAngle = Math.Atan2(dz, dx);
			}
		}

		foreach (PlacedRoad road in layout.Roads)
			Consider(road.Centerline);
		foreach (PlacedRailway railway in layout.Railways)
			Consider(railway.Centerline);
		foreach (PlacedBarrier barrier in layout.Barriers)
			Consider(barrier.Centerline);
		return bestAngle;
	}

	internal static bool TryParseCompassDirection(string? direction, out double angle)
	{
		angle = 0;
		if (string.IsNullOrWhiteSpace(direction))
			return false;
		switch (direction.Trim().ToUpperInvariant())
		{
			case "N": angle = Math.PI * 0.5; return true;
			case "NE": angle = Math.PI * 0.25; return true;
			case "E": angle = 0; return true;
			case "SE": angle = -Math.PI * 0.25; return true;
			case "S": angle = -Math.PI * 0.5; return true;
			case "SW": angle = -Math.PI * 0.75; return true;
			case "W": angle = Math.PI; return true;
			case "NW": angle = Math.PI * 0.75; return true;
			default: return false;
		}
	}

	private static Vec3 RotateLocalOffset(Vec3 center, double alongX, double alongZ, double yawRadians)
	{
		double cos = Math.Cos(yawRadians);
		double sin = Math.Sin(yawRadians);
		return new Vec3(
			center.X + alongX * cos - alongZ * sin,
			0,
			center.Z + alongX * sin + alongZ * cos);
	}

	private static void ExportPointProp(
		StreamWriter sw,
		OsmPointFeature point,
		Vec3 pos,
		double? direction,
		MaterialPalette palette,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions)
	{
		// Signs, signals, barrier arms and zebra stripes are built across the road, so their
		// local X axis is perpendicular to the way. Shelters run parallel to the way.
		double ground = pos.Y;
		double acrossYaw = direction is null ? 0 : direction.Value - Math.PI * 0.5;
		double alongYaw = direction ?? 0;
		switch (point.Kind)
		{
			case OsmPointKind.TrafficSignals:
				// 5 m mast with the signal head centred at driver eye height (~4.2 m).
				WriteLocalBox(sw, pos, 0, 0.18, 0.18, 5.0, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
				WriteLocalBox(sw, pos, 3.65, 0.4, 0.3, 1.1, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
				break;
			case OsmPointKind.Crossing:
				// Three stripes 1.5 m apart still read as a zebra and cost three brushes, not five.
				for (int i = -1; i <= 1; i++)
				{
					Vec3 stripe = RotateLocalOffset(pos, i * 1.5, 0, acrossYaw);
					// Reference: zebra crossing width 4 m.
					WriteLocalBox(sw, stripe, 0.12, 0.5, 4.0, 0.04, palette.Ceiling, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
				}
				if (point.CrossingIsland)
					WriteLocalBox(sw, pos, 0.12, 2.4, 1.0, 0.18, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
				if (point.Kerb is "raised" or "lowered" or "flush")
				{
					double curb = RealisticDimensions.CurbHeightFor(point.Kerb);
					if (curb > 0.05)
					{
						WriteLocalBox(sw, RotateLocalOffset(pos, 2.45, 0, acrossYaw), 0.12, 0.2, 4.0, curb, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
						WriteLocalBox(sw, RotateLocalOffset(pos, -2.45, 0, acrossYaw), 0.12, 0.2, 4.0, curb, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
					}
				}
				break;
			case OsmPointKind.GiveWay:
			case OsmPointKind.StopSign:
			case OsmPointKind.RestrictionSign:
				ExportSignPost(sw, pos, palette, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
				break;
			case OsmPointKind.BusStop:
			case OsmPointKind.TramStop:
				WriteLocalBox(sw, pos, 0, 4.0, 1.4, 0.18, palette.Ground, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				WriteLocalBox(sw, pos, 2.5, 4.4, 1.8, 0.1, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				WriteLocalBox(sw, RotateLocalOffset(pos, -1.8, 0, alongYaw), 0, 0.12, 0.12, 2.5, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				WriteLocalBox(sw, RotateLocalOffset(pos, 1.8, 0, alongYaw), 0, 0.12, 0.12, 2.5, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				break;
			case OsmPointKind.RailwayCrossing:
				WriteLocalBox(sw, pos, 0, 0.15, 0.15, 3.4, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
				WriteLocalBox(sw, pos, 2.9, 1.2, 0.08, 0.3, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
				// Barrier arm at car-window height, reaching across the lane.
				WriteLocalBox(sw, pos, 1.05, 3.2, 0.08, 0.3, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
				break;
			case OsmPointKind.RailwaySwitch:
				WriteLocalBox(sw, pos, 0, 0.6, 0.6, 0.8, palette.RailSteel, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
				break;
			case OsmPointKind.Gate:
				WriteLocalBox(sw, pos, 0, 0.3, 0.3, 2.2, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
				break;
			case OsmPointKind.Pole:
				WriteLocalBox(sw, pos, 0, 0.25, 0.25, 8, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
				WriteLocalBox(sw, pos, 7.1, 1.8, 0.15, 0.15, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
				break;
			case OsmPointKind.Entrance:
				WriteLocalBox(sw, pos, 0.02, 1.4, 0.4, 0.08, palette.Ceiling, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
				break;
			case OsmPointKind.Bench:
			{
				double halfLength = RealisticDimensions.BenchLengthMeters * 0.5;
				double seatTop = RealisticDimensions.BenchSeatHeightMeters - RealisticDimensions.BenchSeatThicknessMeters;
				WriteLocalBox(sw, pos, seatTop, RealisticDimensions.BenchLengthMeters, RealisticDimensions.BenchDepthMeters, RealisticDimensions.BenchSeatThicknessMeters, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				Vec3 back = RotateLocalOffset(pos, 0, (-RealisticDimensions.BenchDepthMeters + RealisticDimensions.BenchBackThicknessMeters) * 0.5, alongYaw) with { Y = ground };
				WriteLocalBox(sw, back, RealisticDimensions.BenchSeatHeightMeters, RealisticDimensions.BenchLengthMeters, RealisticDimensions.BenchBackThicknessMeters, RealisticDimensions.BenchBackHeightMeters - RealisticDimensions.BenchSeatHeightMeters, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				foreach (double side in new[] { -halfLength + 0.1, halfLength - 0.1 })
				{
					Vec3 frame = RotateLocalOffset(pos, side, 0, alongYaw) with { Y = ground };
					WriteLocalBox(sw, frame, 0, 0.08, RealisticDimensions.BenchDepthMeters, seatTop, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				}
				break;
			}
			case OsmPointKind.Cafe:
			{
				double tableTop = RealisticDimensions.CafeTableHeightMeters - RealisticDimensions.CafeTableTopThicknessMeters;
				double parasolBottom = RealisticDimensions.CafeParasolHeightMeters - RealisticDimensions.CafeParasolThicknessMeters;
				WriteLocalBox(sw, pos, tableTop, RealisticDimensions.CafeTableSizeMeters, RealisticDimensions.CafeTableSizeMeters, RealisticDimensions.CafeTableTopThicknessMeters, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				WriteLocalBox(sw, pos, 0, RealisticDimensions.CafePoleSizeMeters, RealisticDimensions.CafePoleSizeMeters, parasolBottom, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				WriteLocalBox(sw, pos, parasolBottom, RealisticDimensions.CafeParasolDiameterMeters, RealisticDimensions.CafeParasolDiameterMeters, RealisticDimensions.CafeParasolThicknessMeters, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				break;
			}
			case OsmPointKind.Memorial:
				WriteLocalBox(sw, pos, 0, RealisticDimensions.MemorialBaseLengthMeters, RealisticDimensions.MemorialBaseDepthMeters, RealisticDimensions.MemorialBaseHeightMeters, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				WriteLocalBox(sw, pos, RealisticDimensions.MemorialBaseHeightMeters, RealisticDimensions.MemorialSteleWidthMeters, RealisticDimensions.MemorialSteleDepthMeters, RealisticDimensions.MemorialSteleHeightMeters, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				break;
			case OsmPointKind.Artwork:
				WriteLocalBox(sw, pos, 0, RealisticDimensions.ArtworkPedestalSizeMeters, RealisticDimensions.ArtworkPedestalSizeMeters, RealisticDimensions.ArtworkPedestalHeightMeters, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				WriteLocalBox(sw, pos, RealisticDimensions.ArtworkPedestalHeightMeters, RealisticDimensions.ArtworkSculptureSizeMeters, RealisticDimensions.ArtworkSculptureSizeMeters, RealisticDimensions.ArtworkSculptureHeightMeters, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				break;
			case OsmPointKind.Toilets:
				WriteLocalBox(sw, pos, 0, RealisticDimensions.ToiletKioskSizeMeters, RealisticDimensions.ToiletKioskSizeMeters, RealisticDimensions.ToiletKioskHeightMeters, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				WriteLocalBox(sw, pos, RealisticDimensions.ToiletKioskHeightMeters, RealisticDimensions.ToiletKioskRoofSizeMeters, RealisticDimensions.ToiletKioskRoofSizeMeters, RealisticDimensions.ToiletKioskRoofThicknessMeters, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				break;
			case OsmPointKind.WasteBin:
				WriteLocalBox(sw, pos, 0, RealisticDimensions.WasteBinSizeMeters, RealisticDimensions.WasteBinSizeMeters, RealisticDimensions.WasteBinHeightMeters, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				break;
			case OsmPointKind.ShopSign:
				WriteLocalBox(sw, pos, 0, 0.08, 0.08, RealisticDimensions.ShopSignPoleHeightMeters, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				WriteLocalBox(sw, pos, RealisticDimensions.ShopSignPlateBottomMeters, RealisticDimensions.ShopSignPlateWidthMeters, RealisticDimensions.ShopSignPlateThicknessMeters, RealisticDimensions.ShopSignPlateHeightMeters, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				break;
			case OsmPointKind.ParkSign:
			{
				double halfWidth = RealisticDimensions.ParkBoardWidthMeters * 0.5 - 0.1;
				foreach (double side in new[] { -halfWidth, halfWidth })
				{
					Vec3 post = RotateLocalOffset(pos, side, 0, alongYaw) with { Y = ground };
					WriteLocalBox(sw, post, 0, 0.08, 0.08, RealisticDimensions.ParkPostHeightMeters, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				}
				WriteLocalBox(sw, pos, RealisticDimensions.ParkBoardBottomMeters, RealisticDimensions.ParkBoardWidthMeters, RealisticDimensions.ParkBoardThicknessMeters, RealisticDimensions.ParkBoardHeightMeters, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				break;
			}
			case OsmPointKind.StopPosition:
				WriteLocalBox(sw, pos, 0, 0.08, 0.08, RealisticDimensions.StopPoleHeightMeters, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				WriteLocalBox(sw, pos, RealisticDimensions.StopPoleHeightMeters - RealisticDimensions.StopFlagSizeMeters - 0.1, RealisticDimensions.StopFlagSizeMeters, 0.06, RealisticDimensions.StopFlagSizeMeters, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				break;
			case OsmPointKind.Bollard:
				WriteLocalBox(sw, pos, 0, RealisticDimensions.BollardDiameterMeters, RealisticDimensions.BollardDiameterMeters, RealisticDimensions.BollardHeightMeters, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				break;
			case OsmPointKind.Block:
				WriteLocalBox(sw, pos, 0, RealisticDimensions.BlockLengthMeters, RealisticDimensions.BlockDepthMeters, RealisticDimensions.BlockHeightMeters, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				break;
			case OsmPointKind.Kerb:
				WriteLocalBox(sw, pos, 0, RealisticDimensions.KerbLengthMeters, RealisticDimensions.KerbWidthMeters, RealisticDimensions.KerbHeightMeters, palette.Wall, unitsPerMeter, ref brushCount, ref planeDefinitions, alongYaw);
				break;
			default:
			{
				IReadOnlyList<PointPropPart> parts = PointPropBuilder.Build(point);
				if (parts.Count == 0)
				{
					WriteLocalBox(sw, pos, 0, 0.4, 0.4, 1.0, palette.Roof, unitsPerMeter, ref brushCount, ref planeDefinitions, acrossYaw);
					break;
				}
				foreach (PointPropPart part in parts)
				{
					double yaw = part.Across ? acrossYaw : alongYaw;
					Vec3 center = RotateLocalOffset(pos, part.LocalX, part.LocalZ, yaw) with { Y = ground };
					WriteLocalBox(sw, center, part.BottomMeters, part.SizeXMeters, part.SizeZMeters, part.HeightMeters, PointMaterialForSlot(palette, part.Slot), unitsPerMeter, ref brushCount, ref planeDefinitions, yaw);
				}
				break;
			}
		}
	}

	private static string PointMaterialForSlot(MaterialPalette palette, PointPropSlot slot) => slot switch
	{
		PointPropSlot.Roof => palette.Roof,
		PointPropSlot.Ground => palette.Ground,
		PointPropSlot.Ceiling => palette.Ceiling,
		PointPropSlot.RailSteel => palette.RailSteel,
		_ => palette.Wall,
	};

	private static void ExportForestPatch(
		StreamWriter sw,
		PlacedVegetation veg,
		MaterialPalette palette,
		double unitsPerMeter,
		string topMaterial,
		string sideMaterial,
		ref int brushCount,
		ref int planeDefinitions)
	{
		if (veg.Footprint == null)
			return;

		const double topHeight = 0.05;
		const double bottomHeight = -0.05;

		// Export the vegetation footprint as thin convex ground patches.
		IReadOnlyList<Polygon> parts = PreparePrismParts(veg.Footprint.EnsureCcw(), unitsPerMeter);
		foreach (Polygon part in parts)
		{
			sw.Write("\n{\n");
			brushCount++;
			planeDefinitions += part.Count + 2;
			WriteConvexPrismFaces(sw, part, topHeight, bottomHeight, topMaterial, sideMaterial, palette.Ground, unitsPerMeter);
			sw.Write("}\n");
		}
	}

	private static void ExportGrassPatch(
		StreamWriter sw,
		PlacedVegetation veg,
		MaterialPalette palette,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions)
	{
		ExportForestPatch(sw, veg, palette, unitsPerMeter, palette.Grass, palette.Ground, ref brushCount, ref planeDefinitions);
	}

	private static void ExportScrubPatch(
		StreamWriter sw,
		PlacedVegetation veg,
		MaterialPalette palette,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions)
	{
		ExportForestPatch(sw, veg, palette, unitsPerMeter, palette.Grass, palette.Ground, ref brushCount, ref planeDefinitions);
	}
}
