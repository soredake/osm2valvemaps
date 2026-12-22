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
			double h1 = building.MinHeight * unitsPerMeter;
			double h2 = building.Height * unitsPerMeter;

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
						Vec3 v1 = ExportHelpers.ToMapCoordinates(a, building.MinHeight, unitsPerMeter);
						Vec3 v2 = ExportHelpers.ToMapCoordinates(b, building.MinHeight, unitsPerMeter);
						Vec3 v3 = ExportHelpers.ToMapCoordinates(b, building.Height, unitsPerMeter);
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
}
