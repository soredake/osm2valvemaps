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

	public sealed record MapExportResult(int Brushes, int Entities, int PlaneDefinitions, int DiscardedDegenerateParts);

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
		using StreamWriter sw = ExportHelpers.CreateWriter(path);

		sw.Write($"// Game: {profile.GameTitle}\n");
		sw.Write("// Format: Valve\n\n{\n");
		sw.Write($"\"wad\" \"{options.Wad ?? string.Empty}\"\n");
		sw.Write("\"classname\" \"worldspawn\"\n");
		sw.Write("\"mapversion\" \"220\"\n");
		sw.Write($"\"skyname\" \"{Skyname}\"\n");

		foreach (PlacedBuilding building in layout.Buildings)
		{
			cancellationToken.ThrowIfCancellationRequested();
			var extent = BuildingVerticalExtent.Resolve(building.Height, building.MinHeight);
			double bottomMeters = extent.BottomMeters;
			double topMeters = extent.TopMeters;
			double h1 = bottomMeters * unitsPerMeter;
			double h2 = topMeters * unitsPerMeter;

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
					sw.Write("\n{\n");
					brushCount++;
					planeDefinitions += part.Count + 2;

					for (int j = 0; j < part.Count; j++)
					{
						Vec3 a = part.At(j);
						Vec3 b = part.At(j + 1);
						Vec3 v1 = ExportHelpers.ToMapCoordinates(a, bottomMeters, unitsPerMeter);
						Vec3 v2 = ExportHelpers.ToMapCoordinates(b, bottomMeters, unitsPerMeter);
						Vec3 v3 = ExportHelpers.ToMapCoordinates(b, topMeters, unitsPerMeter);
						Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();
						WriteFace(sw, v1, v2, v3, palette.Wall, uaxis, new Vec3(0, 0, -1));
					}

					// Top and bottom planes use fixed triangles on the horizontal planes z = h2 / h1.
					WriteFace(sw,
						new Vec3(0, 50, h2), new Vec3(50, 50, h2), new Vec3(50, 0, h2),
						palette.Roof, new Vec3(1, 0, 0), new Vec3(0, -1, 0));
					WriteFace(sw,
						new Vec3(0, 0, h1), new Vec3(50, 0, h1), new Vec3(50, 50, h1),
						palette.Ceiling, new Vec3(1, 0, 0), new Vec3(0, -1, 0));

					sw.Write("}\n");
				}
			}
		}

		IReadOnlyList<(Vec3 Min, Vec3 Max)> boxes = shell.Boxes;
		for (int i = 0; i < boxes.Count; i++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			string material = i == 1 ? palette.Ground : palette.Sky;
			WriteBoxSolid(sw, boxes[i].Min, boxes[i].Max, material);
			brushCount++;
			planeDefinitions += 6;
		}

		// Roads and vegetation are world geometry and must be emitted inside worldspawn.
		ExportRoads(sw, layout, options, profile, palette, unitsPerMeter, ref brushCount, ref planeDefinitions, ref brushModel, ref entityCount);
		ExportVegetation(sw, layout, options, profile, palette, unitsPerMeter, ref brushCount, ref planeDefinitions, ref brushModel, ref entityCount);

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
		sw.Write("\n{\n");
		sw.Write($"\"classname\" \"{profile.SpawnClass}\"\n");
		sw.Write($"\"origin\" \"{new Vec3(spawn.X, spawn.Y, spawnHeight)}\"\n");
		sw.Write("\"angles\" \"0 0 0\"\n");
		sw.Write("}\n");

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

		return new MapExportResult(brushCount, entityCount, planeDefinitions, discardedDegenerateParts);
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
		Polygon? snapped = SimplifyGoldSrcPart(part, unitsPerMeter);
		if (snapped is null)
			return [];

		IReadOnlyList<Polygon> candidates = snapped.IsConvex()
			? [snapped]
			: ConvexPartitioner.Partition(snapped);
		var result = new List<Polygon>(candidates.Count);
		foreach (Polygon candidate in candidates)
		{
			Polygon? cleaned = SimplifyGoldSrcPart(candidate, unitsPerMeter);
			if (cleaned is null)
				continue;

			if (cleaned.IsConvex())
				result.Add(cleaned);
			else
				result.AddRange(ConvexPartitioner.Partition(cleaned));
		}

		return result;
	}

	private static Polygon? SimplifyGoldSrcPart(Polygon part, double unitsPerMeter)
	{
		double gridUnits = Math.Min(MaximumCoordinateGridUnits, unitsPerMeter / ReferenceUnitsPerMeter);
		double minimumWallAltitude = gridUnits * 0.5;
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
				if (altitude <= minimumWallAltitude)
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

	private static void WriteFace(StreamWriter sw, Vec3 v1, Vec3 v2, Vec3 v3, string material, Vec3 uaxis, Vec3 vaxis)
	{
		sw.Write($"( {v1} ) ( {v2} ) ( {v3} ) {material} ");
		sw.Write($"{ExportHelpers.TextureAxis(uaxis)} {ExportHelpers.TextureAxis(vaxis)} 0 1.0 1.0\n");
	}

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

	private static void ExportRoads(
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
		if (layout.Roads.Count == 0)
			return;

		const double roadHeight = 0.1; // Slight elevation above ground (metres)
		const double roadThickness = 0.2;
		double bottomHeight = roadHeight - roadThickness;

		foreach (PlacedRoad road in layout.Roads)
		{
			Vec3[] centerline = road.Centerline;
			double halfWidth = road.Width * 0.5;

			// Create road segments as rectangular brushes along the centerline
			for (int i = 0; i < centerline.Length - 1; i++)
			{
				Vec3 a = centerline[i];
				Vec3 b = centerline[i + 1];

				Vec3 dir = new Vec3(b.X - a.X, 0, b.Z - a.Z);
				double len = Math.Sqrt(dir.X * dir.X + dir.Z * dir.Z);
				if (len < 1e-6)
					continue;

				dir = new Vec3(dir.X / len, 0, dir.Z / len);
				// Perpendicular vector (rotate 90 degrees CCW)
				Vec3 perp = new Vec3(-dir.Z, 0, dir.X);

				// Four corners of the road segment in local map metres
				Vec3 c1 = new(a.X + perp.X * halfWidth, 0, a.Z + perp.Z * halfWidth);
				Vec3 c2 = new(a.X - perp.X * halfWidth, 0, a.Z - perp.Z * halfWidth);
				Vec3 c3 = new(b.X - perp.X * halfWidth, 0, b.Z - perp.Z * halfWidth);
				Vec3 c4 = new(b.X + perp.X * halfWidth, 0, b.Z + perp.Z * halfWidth);
				Polygon corners = new Polygon(new[] { c1, c2, c3, c4 }).EnsureCcw();

				sw.Write("\n{\n");
				brushCount++;
				planeDefinitions += corners.Count + 2;
				WriteConvexPrismFaces(sw, corners, roadHeight, bottomHeight, palette.Ground, palette.Wall, palette.Ground, unitsPerMeter);
				sw.Write("}\n");
			}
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
						ExportForestPatch(sw, veg, palette, unitsPerMeter, ref brushCount, ref planeDefinitions);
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
		double height = Math.Max(1.0, veg.Source.Height ?? 10.0);
		const int sides = 8;
		double trunkHeight = height * 0.45;
		Vec3 pos = veg.Position;

		// Tapered octagonal trunk instead of a square box.
		sw.Write("\n{\n");
		brushCount++;
		planeDefinitions += sides + 2;
		WriteConvexFrustumFaces(
			sw,
			RegularPolygon(pos, 0.45, sides),
			RegularPolygon(pos, 0.3, sides),
			0,
			trunkHeight,
			palette.Wall,
			palette.Wall,
			palette.Wall,
			unitsPerMeter);
		sw.Write("}\n");

		// Stepped, tapering canopy: a rough cone reads as a tree and avoids the
		// "stack of boxes" silhouette that plain axis-aligned brushes produce.
		double[] radii = [3.0, 2.2, 1.4, 0.4];
		double[] levels = [height * 0.3, height * 0.58, height * 0.82, height];
		for (int tier = 0; tier < radii.Length - 1; tier++)
		{
			// Slightly overlap tiers so no two brush faces are coplanar.
			double bottom = levels[tier] - (tier == 0 ? 0 : 0.05);
			sw.Write("\n{\n");
			brushCount++;
			planeDefinitions += sides + 2;
			WriteConvexFrustumFaces(
				sw,
				RegularPolygon(pos, radii[tier], sides),
				RegularPolygon(pos, radii[tier + 1], sides),
				bottom,
				levels[tier + 1],
				palette.Roof,
				palette.Roof,
				palette.Roof,
				unitsPerMeter);
			sw.Write("}\n");
		}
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

	private static void ExportForestPatch(
		StreamWriter sw,
		PlacedVegetation veg,
		MaterialPalette palette,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions)
	{
		if (veg.Footprint == null)
			return;

		const double topHeight = 0.05;
		const double bottomHeight = -0.05;

		// Export the vegetation footprint as thin convex ground patches.
		Polygon footprint = veg.Footprint.EnsureCcw();
		IReadOnlyList<Polygon> parts = footprint.IsConvex() ? [footprint] : ConvexPartitioner.Partition(footprint);
		foreach (Polygon part in parts)
		{
			sw.Write("\n{\n");
			brushCount++;
			planeDefinitions += part.Count + 2;
			WriteConvexPrismFaces(sw, part, topHeight, bottomHeight, palette.Ground, palette.Wall, palette.Ground, unitsPerMeter);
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
		ExportForestPatch(sw, veg, palette, unitsPerMeter, ref brushCount, ref planeDefinitions);
	}

	private static void ExportScrubPatch(
		StreamWriter sw,
		PlacedVegetation veg,
		MaterialPalette palette,
		double unitsPerMeter,
		ref int brushCount,
		ref int planeDefinitions)
	{
		ExportForestPatch(sw, veg, palette, unitsPerMeter, ref brushCount, ref planeDefinitions);
	}
}
