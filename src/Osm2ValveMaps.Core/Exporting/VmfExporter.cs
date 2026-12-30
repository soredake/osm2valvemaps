namespace Osm2ValveMaps.Core;

/// <summary>Valve Map Format (VMF, formatversion 100) exporter for Source Engine / Hammer++.</summary>
public static class VmfExporter
{
	private const int LightmapScale = 32;
	private const string Skyname = "sky_day01_01";
	private const string DetailVbsp = "detail.vbsp";
	private const string DetailMaterial = "detail/detailsprites";
	private const double SourcePlayerSpawnHeight = 1.0; // Source player origin is at the feet.
	private const double GoldSrcPlayerSpawnHeight = 36.0; // GoldSrc player hull is centred on the origin.

	public sealed record VmfExportResult(int Solids, int Entities);

	public static VmfExportResult Export(string path, MapLayout layout, MapOptions options, CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		ArgumentNullException.ThrowIfNull(layout);
		ArgumentNullException.ThrowIfNull(options);
		options.Validate();

		TargetProfile profile = options.TargetProfile;
		MaterialPalette palette = MaterialPalette.ForProfile(profile, options.Materials);
		ShellGeometry shell = ShellGeometry.Compute(layout, options, profile, $"VMF ({profile.Name})");
		double unitsPerMeter = options.UnitsPerMeter;

		long nextId = 2; // worldspawn uses id 1
		int solidCount = 0;

		using StreamWriter sw = ExportHelpers.CreateWriter(path);
		sw.Write("versioninfo\n{\n");
		sw.Write("\"editorversion\" \"400\"\n");
		sw.Write("\"editorbuild\" \"8860\"\n");
		sw.Write("\"mapversion\" \"1\"\n");
		sw.Write("\"formatversion\" \"100\"\n");
		sw.Write("\"prefab\" \"0\"\n");
		sw.Write("}\n");
		sw.Write("visgroups\n{\n}\n");
		sw.Write("viewsettings\n{\n");
		sw.Write("\"bSnapToGrid\" \"1\"\n");
		sw.Write("\"bShowGrid\" \"1\"\n");
		sw.Write("\"bShowLogicalGrid\" \"0\"\n");
		sw.Write("\"nGridSpacing\" \"1\"\n");
		sw.Write("\"bShow3DGrid\" \"0\"\n");
		sw.Write("}\n");
		sw.Write("world\n{\n");
		sw.Write("\"id\" \"1\"\n\"classname\" \"worldspawn\"\n\"mapversion\" \"1\"\n\"skyname\" \"" + Skyname + "\"\n");
		if (profile.Family == EngineFamily.Source)
			sw.Write($"\"detailvbsp\" \"{DetailVbsp}\"\n\"detailmaterial\" \"{DetailMaterial}\"\n");

		foreach (PlacedBuilding building in layout.Buildings)
		{
			cancellationToken.ThrowIfCancellationRequested();
			WriteBuildings(sw, building, palette, unitsPerMeter, profile.Family, options.FuncDetail, ref nextId, ref solidCount);
		}

		IReadOnlyList<(Vec3 Min, Vec3 Max)> boxes = shell.Boxes;
		for (int i = 0; i < boxes.Count; i++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			string material = i == 1 ? palette.Ground : palette.Sky;
			WriteBoxSolid(sw, nextId++, boxes[i].Min, boxes[i].Max, material);
			solidCount++;
		}

		// Export roads and vegetation ground patches inside world
		ExportRoads(sw, layout, options, profile, palette, unitsPerMeter, ref nextId, ref solidCount);
		ExportVegetationSolids(sw, layout, options, profile, palette, unitsPerMeter, ref nextId, ref solidCount);
		ExportLayerFeatureSolids(sw, layout, palette, unitsPerMeter, ref nextId, ref solidCount);

		sw.Write("}\n"); // end world

		long environmentId = nextId++;
		WriteEntity(sw, environmentId, new (string Key, string Value)[]
		{
			("classname", "light_environment"),
			("origin", shell.LightOrigin.ToString()),
			("angles", "0 345 0"),
			("pitch", "-60"),
			("SunSpreadAngle", "1"),
			("_ambient", "255 255 255 20"),
			("_ambientHDR", "-1 -1 -1 1"),
			("_AmbientScaleHDR", "1"),
			("_light", "255 255 255 200"),
			("_lightHDR", "-1 -1 -1 1"),
			("_lightscaleHDR", "1")
		});

		Vec3 spawn = shell.SpawnPlanPosition;
		double spawnHeight = profile.Family == EngineFamily.Source ? SourcePlayerSpawnHeight : GoldSrcPlayerSpawnHeight;
		WriteEntity(sw, nextId++, new (string Key, string Value)[]
		{
			("classname", profile.SpawnClass),
			("origin", new Vec3(spawn.X, spawn.Y, spawnHeight).ToString()),
			("angles", "0 0 0")
		});

		// Export tree entities at top level
		int entityCount = 2;
		ExportTreeEntities(sw, layout, unitsPerMeter, ref nextId, ref entityCount);

		return new VmfExportResult(solidCount, entityCount);
	}

	private static void WriteBuildings(
		StreamWriter sw,
		PlacedBuilding building,
		MaterialPalette palette,
		double unitsPerMeter,
		EngineFamily family,
		bool funcDetail,
		ref long nextId,
		ref int solidCount)
	{
		if (family != EngineFamily.Source || !funcDetail)
		{
			WriteBuildingSolid(sw, building, palette, unitsPerMeter, ref nextId, ref solidCount);
			return;
		}

		// Source only: a func_detail is merged into the world at compile time, so a facade no
		// longer splits a visleaf or a portal. Buildings are the largest brush group, and this is
		// the single largest compile-time win for Hammer users.
		sw.Write("entity\n{\n");
		sw.Write($"\t\"id\" \"{nextId++}\"\n");
		sw.Write("\t\"classname\" \"func_detail\"\n");
		WriteBuildingSolid(sw, building, palette, unitsPerMeter, ref nextId, ref solidCount);
		sw.Write("}\n");
	}

	private static void WriteBuildingSolid(
		StreamWriter sw,
		PlacedBuilding building,
		MaterialPalette palette,
		double unitsPerMeter,
		ref long nextId,
		ref int solidCount)
	{
		var extent = BuildingVerticalExtent.Resolve(building.Height, building.MinHeight);
		double bottomMeters = extent.BottomMeters + building.GroundHeightMeters;
		double topMeters = extent.TopMeters + building.GroundHeightMeters;
		bool pitched = RoofGeometry.IsPitched(building.Source.RoofShape);

		foreach (Polygon sourcePart in building.Parts)
		{
			Polygon? part = SimplifyVmfPolygon(sourcePart, unitsPerMeter);
			if (part is null)
				continue;

			double roofHeight = pitched ? RoofGeometry.HeightMeters(building, part) : 0;
			double eaveMeters = pitched
				? RoofGeometry.EaveTopMeters(building.Source, bottomMeters, topMeters, roofHeight)
				: topMeters;

			// Local footprints are CCW in X/Z, but Hammer's +Y is north; reverse the ring so
			// every wall plane normal points outward.
			Polygon outline = part.EnsureCcw().Reversed();

			sw.Write("solid\n{\n");
			sw.Write($"\t\"id\" \"{nextId++}\"\n");
			solidCount++;

			for (int j = 0; j < outline.Count; j++)
			{
				Vec3 a = outline.At(j);
				Vec3 b = outline.At(j + 1);

				// Wall plane: two points at the bottom edge, one at the top of the next edge.
				Vec3 v1 = ExportHelpers.ToMapCoordinates(a, bottomMeters, unitsPerMeter);
				Vec3 v2 = ExportHelpers.ToMapCoordinates(b, bottomMeters, unitsPerMeter);
				Vec3 v3 = ExportHelpers.ToMapCoordinates(b, eaveMeters, unitsPerMeter);
				Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();

				WriteBuildingSide(sw, v1, v2, v3, uaxis, palette.Wall);
			}

			// One plane per horizontal cap: a convex brush cannot carry coplanar duplicate sides.
			WriteCapSide(sw, outline, eaveMeters, palette.Roof, upward: true, unitsPerMeter);
			WriteCapSide(sw, outline, bottomMeters, palette.Ceiling, upward: false, unitsPerMeter);

			sw.Write("}\n");

			if (pitched)
				WriteRoofSolid(sw, outline, eaveMeters, roofHeight, palette.Roof, unitsPerMeter, ref nextId, ref solidCount);
		}
	}

	/// <summary>Writes one pitched roof cap (pyramid) as a solid over a convex footprint part.</summary>
	private static void WriteRoofSolid(
		StreamWriter sw,
		Polygon outline,
		double topMeters,
		double roofHeightMeters,
		string material,
		double unitsPerMeter,
		ref long nextId,
		ref int solidCount)
	{
		if (roofHeightMeters <= 0 || outline.Count < 3)
			return;
		var points = new Vec3[outline.Count];
		for (int i = 0; i < outline.Count; i++)
			points[i] = outline.At(i);
		Vec3 apexLocal = RoofGeometry.Apex(points);
		Vec3 apex = ExportHelpers.ToMapCoordinates(apexLocal, topMeters + roofHeightMeters, unitsPerMeter);

		sw.Write("solid\n{\n");
		sw.Write($"\t\"id\" \"{nextId++}\"\n");
		solidCount++;
		for (int j = 0; j < outline.Count; j++)
		{
			Vec3 a = outline.At(j);
			Vec3 b = outline.At(j + 1);
			Vec3 v1 = ExportHelpers.ToMapCoordinates(a, topMeters, unitsPerMeter);
			Vec3 v2 = ExportHelpers.ToMapCoordinates(b, topMeters, unitsPerMeter);
			Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();
			WriteBuildingSide(sw, v1, v2, apex, uaxis, material);
		}
		WriteCapSide(sw, outline, topMeters, material, upward: false, unitsPerMeter);
		sw.Write("}\n");
	}

	/// <summary>
	/// Removes duplicate and near-collinear vertices. Adjacent collinear edges become two
	/// coplanar side planes, which VBSP/BSP rejects as a duplicate plane in one brush.
	/// </summary>
	private static Polygon? SimplifyVmfPolygon(Polygon source, double unitsPerMeter)
	{
		if (source.Count < 3)
			return null;

		var vertices = new List<Vec3>(source.Count);
		foreach (Vec3 vertex in source.Vertices)
		{
			var flat = new Vec3(vertex.X, 0, vertex.Z);
			if (vertices.Count == 0 || Vec3.DistanceXZ(vertices[^1], flat) * unitsPerMeter > 1e-6)
				vertices.Add(flat);
		}
		if (vertices.Count > 1 && Vec3.DistanceXZ(vertices[0], vertices[^1]) * unitsPerMeter <= 1e-6)
			vertices.RemoveAt(vertices.Count - 1);

		const double minimumAltitudeUnits = 0.01;
		bool removed;
		do
		{
			removed = false;
			for (int i = 0; i < vertices.Count && vertices.Count >= 3; i++)
			{
				Vec3 previous = vertices[(i - 1 + vertices.Count) % vertices.Count];
				Vec3 current = vertices[i];
				Vec3 next = vertices[(i + 1) % vertices.Count];
				double baseline = Vec3.DistanceXZ(previous, next);
				double altitude = baseline <= 1e-9
					? 0
					: 2.0 * Math.Abs(Geometry2D.Area(previous, current, next)) / baseline;
				if (altitude * unitsPerMeter <= minimumAltitudeUnits)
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
		return Math.Abs(simplified.SignedArea()) * unitsPerMeter * unitsPerMeter > 1e-6 ? simplified : null;
	}

	/// <summary>Writes a horizontal cap plane through three non-collinear footprint vertices.</summary>
	private static void WriteCapSide(
		StreamWriter sw,
		Polygon outline,
		double heightMeters,
		string material,
		bool upward,
		double unitsPerMeter)
	{
		if (!TryFindCapTriangle(outline, out Vec3 a, out Vec3 b, out Vec3 c))
			return;

		Vec3 v1 = ExportHelpers.ToMapCoordinates(a, heightMeters, unitsPerMeter);
		Vec3 v2 = ExportHelpers.ToMapCoordinates(b, heightMeters, unitsPerMeter);
		Vec3 v3 = ExportHelpers.ToMapCoordinates(c, heightMeters, unitsPerMeter);
		// The outline is clockwise in Hammer XY, so (0,1,2) faces +Z; swap two points for -Z.
		if (upward)
			WriteFace(sw, v1, v2, v3, material, new Vec3(1, 0, 0), new Vec3(0, -1, 0));
		else
			WriteFace(sw, v1, v3, v2, material, new Vec3(1, 0, 0), new Vec3(0, -1, 0));
	}

	private static bool TryFindCapTriangle(Polygon outline, out Vec3 a, out Vec3 b, out Vec3 c)
	{
		a = outline.At(0);
		for (int i = 1; i < outline.Count - 1; i++)
		{
			b = outline.At(i);
			c = outline.At(i + 1);
			if (Math.Abs(Geometry2D.Area(a, b, c)) > 1e-9)
				return true;
		}
		b = default;
		c = default;
		return false;
	}

	private static void WriteBuildingSide(StreamWriter sw, Vec3 v1, Vec3 v2, Vec3 v3, Vec3 uaxis, string material)
	{
		sw.Write("\tside\n\t{\n");
		sw.Write($"\t\t\"plane\" \"({v1}) ({v2}) ({v3})\"\n");
		sw.Write($"\t\t\"material\" \"{material}\"\n");
		sw.Write($"\t\t\"uaxis\" \"[{Vec3.Format(uaxis.X)} {Vec3.Format(uaxis.Y)} 0 0] 0.25\"\n");
		sw.Write("\t\t\"vaxis\" \"[0 0 -1 0] 0.25\"\n");
		sw.Write($"\t\t\"lightmapscale\" \"{LightmapScale}\"\n");
		sw.Write("\t}\n");
	}

	private static void WriteFace(StreamWriter sw, Vec3 v1, Vec3 v2, Vec3 v3, string material, Vec3 uaxis, Vec3 vaxis)
	{
		sw.Write("\tside\n\t{\n");
		sw.Write($"\t\t\"plane\" \"({v1}) ({v2}) ({v3})\"\n");
		sw.Write($"\t\t\"material\" \"{material}\"\n");
		sw.Write($"\t\t\"uaxis\" \"[{Vec3.Format(uaxis.X)} {Vec3.Format(uaxis.Y)} {Vec3.Format(uaxis.Z)} 0] 0.25\"\n");
		sw.Write($"\t\t\"vaxis\" \"[{Vec3.Format(vaxis.X)} {Vec3.Format(vaxis.Y)} {Vec3.Format(vaxis.Z)} 0] 0.25\"\n");
		sw.Write($"\t\t\"lightmapscale\" \"{LightmapScale}\"\n");
		sw.Write("\t}\n");
	}

	private static void WriteEntity(StreamWriter sw, long id, IEnumerable<(string Key, string Value)> keys)
	{
		sw.Write("entity\n{\n");
		sw.Write($"\t\"id\" \"{id}\"\n");
		foreach ((string key, string value) in keys)
			sw.Write($"\t\"{key}\" \"{value}\"\n");
		sw.Write("}\n");
	}

	/// <summary>Writes an axis-aligned box as a six-sided VMF solid using the established outward plane ordering.</summary>
	private static void WriteBoxSolid(StreamWriter sw, long solidId, Vec3 bbmin, Vec3 bbmax, string material)
	{
		sw.Write("solid\n{\n");
		sw.Write($"\t\"id\" \"{solidId}\"\n");

		WriteBoxSide(sw, new Vec3(bbmin.X, bbmax.Y, bbmax.Z), bbmax, new Vec3(bbmax.X, bbmin.Y, bbmax.Z), new Vec3(0, -1, 0), material);
		WriteBoxSide(sw, new Vec3(bbmin.X, bbmax.Y, bbmax.Z), new Vec3(bbmin.X, bbmin.Y, bbmax.Z), bbmin, new Vec3(0, 0, -1), material);
		WriteBoxSide(sw, new Vec3(bbmax.X, bbmax.Y, bbmin.Z), new Vec3(bbmax.X, bbmin.Y, bbmin.Z), new Vec3(bbmax.X, bbmin.Y, bbmax.Z), new Vec3(0, 0, -1), material);
		WriteBoxSide(sw, bbmax, new Vec3(bbmin.X, bbmax.Y, bbmax.Z), new Vec3(bbmin.X, bbmax.Y, bbmin.Z), new Vec3(0, 0, -1), material);
		WriteBoxSide(sw, new Vec3(bbmax.X, bbmin.Y, bbmin.Z), bbmin, new Vec3(bbmin.X, bbmin.Y, bbmax.Z), new Vec3(0, 0, -1), material);
		WriteBoxSide(sw, new Vec3(bbmax.X, bbmin.Y, bbmin.Z), new Vec3(bbmax.X, bbmax.Y, bbmin.Z), new Vec3(bbmin.X, bbmax.Y, bbmin.Z), new Vec3(-1, 0, 0), material);

		sw.Write("}\n");
	}

	private static void WriteBoxSide(StreamWriter sw, Vec3 v1, Vec3 v2, Vec3 v3, Vec3 vaxis, string material)
	{
		Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();

		sw.Write("\tside\n\t{\n");
		sw.Write($"\t\t\"plane\" \"({v1}) ({v2}) ({v3})\"\n");
		sw.Write($"\t\t\"material\" \"{material}\"\n");
		sw.Write($"\t\t\"uaxis\" \"[{Vec3.Format(uaxis.X)} {Vec3.Format(uaxis.Y)} 0 0] 0.25\"\n");
		sw.Write($"\t\t\"vaxis\" \"[{Vec3.Format(vaxis.X)} {Vec3.Format(vaxis.Y)} {Vec3.Format(vaxis.Z)} 0] 0.25\"\n");
		sw.Write($"\t\t\"lightmapscale\" \"{LightmapScale}\"\n");
		sw.Write("\t}\n");
	}

	private static void ExportRoads(
		StreamWriter sw,
		MapLayout layout,
		MapOptions options,
		TargetProfile profile,
		MaterialPalette palette,
		double unitsPerMeter,
		ref long nextId,
		ref int solidCount)
	{
		if (layout.Roads.Count == 0)
			return;

		foreach (PlacedRoad road in layout.Roads)
		{
			double sidewalkWidth = RealisticDimensions.SidewalkWidthFor(road.Source.HighwayType);
			double verticalOffset = road.IsTunnel
				? RealisticDimensions.TunnelRoadSurfaceDepthMeters - RealisticDimensions.RoadSurfaceHeightMeters
				: road.VerticalOffsetMeters;
			Vec3[] centerline = road.Centerline;
			double halfWidth = road.Width * 0.5;

			// Create road segments as solid brushes along the centerline
			for (int i = 0; i < centerline.Length - 1; i++)
			{
				Vec3 a = centerline[i];
				Vec3 b = centerline[i + 1];

				// Ground profile from ele samples; without it the whole ribbon stays on the flat plane.
				double segmentOffset = verticalOffset;
				if (road.GroundProfileMeters.Count > i + 1)
					segmentOffset += (road.GroundProfileMeters[i] + road.GroundProfileMeters[i + 1]) * 0.5;
				double segmentRoadHeight = RealisticDimensions.RoadSurfaceHeightMeters + segmentOffset;
				double segmentBottomHeight = road.IsTunnel
					? segmentRoadHeight - RealisticDimensions.RoadThicknessMeters
					: RealisticDimensions.RoadBottomHeightMeters + segmentOffset;
				double segmentSidewalkTop = road.IsTunnel
					? segmentRoadHeight
					: RealisticDimensions.SidewalkSurfaceFor(road.Source.Kerb) + segmentOffset;

				Vec3 dir = new Vec3(b.X - a.X, 0, b.Z - a.Z);
				double len = Math.Sqrt(dir.X * dir.X + dir.Z * dir.Z);
				if (len < 1e-6)
					continue;

				dir = new Vec3(dir.X / len, 0, dir.Z / len);
				Vec3 perp = new Vec3(-dir.Z, 0, dir.X);

				Vec3 c1 = new(a.X + perp.X * halfWidth, 0, a.Z + perp.Z * halfWidth);
				Vec3 c2 = new(a.X - perp.X * halfWidth, 0, a.Z - perp.Z * halfWidth);
				Vec3 c3 = new(b.X - perp.X * halfWidth, 0, b.Z - perp.Z * halfWidth);
				Vec3 c4 = new(b.X + perp.X * halfWidth, 0, b.Z + perp.Z * halfWidth);
				Polygon corners = new Polygon(new[] { c1, c2, c3, c4 }).EnsureCcw();

				WritePrismSolid(sw, nextId++, corners, segmentRoadHeight, segmentBottomHeight, palette.Road, palette.Wall, palette.Ground, unitsPerMeter, ref solidCount);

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
					WritePrismSolid(sw, nextId++, ceiling, ceilingTop, ceilingBottom, palette.Wall, palette.Wall, palette.Wall, unitsPerMeter, ref solidCount);
					Polygon leftWall = new Polygon(new[]
					{
						new Vec3(a.X + perp.X * halfWidth, 0, a.Z + perp.Z * halfWidth),
						new Vec3(a.X + perp.X * outer, 0, a.Z + perp.Z * outer),
						new Vec3(b.X + perp.X * outer, 0, b.Z + perp.Z * outer),
						new Vec3(b.X + perp.X * halfWidth, 0, b.Z + perp.Z * halfWidth),
					}).EnsureCcw();
					WritePrismSolid(sw, nextId++, leftWall, ceilingTop, segmentBottomHeight, palette.Wall, palette.Wall, palette.Wall, unitsPerMeter, ref solidCount);
					Polygon rightWall = new Polygon(new[]
					{
						new Vec3(a.X - perp.X * outer, 0, a.Z - perp.Z * outer),
						new Vec3(a.X - perp.X * halfWidth, 0, a.Z - perp.Z * halfWidth),
						new Vec3(b.X - perp.X * halfWidth, 0, b.Z - perp.Z * halfWidth),
						new Vec3(b.X - perp.X * outer, 0, b.Z - perp.Z * outer),
					}).EnsureCcw();
					WritePrismSolid(sw, nextId++, rightWall, ceilingTop, segmentBottomHeight, palette.Wall, palette.Wall, palette.Wall, unitsPerMeter, ref solidCount);
				}

				if (!road.IsTunnel && road.Source.HasSidewalkLeft)
				{
					Polygon left = new Polygon(new[]
					{
						new Vec3(a.X + perp.X * halfWidth, 0, a.Z + perp.Z * halfWidth),
						new Vec3(a.X + perp.X * (halfWidth + sidewalkWidth), 0, a.Z + perp.Z * (halfWidth + sidewalkWidth)),
						new Vec3(b.X + perp.X * (halfWidth + sidewalkWidth), 0, b.Z + perp.Z * (halfWidth + sidewalkWidth)),
						new Vec3(b.X + perp.X * halfWidth, 0, b.Z + perp.Z * halfWidth),
					}).EnsureCcw();
					WritePrismSolid(sw, nextId++, left, segmentSidewalkTop, segmentBottomHeight, palette.Wall, palette.Wall, palette.Ground, unitsPerMeter, ref solidCount);
				}

				if (!road.IsTunnel && road.Source.HasSidewalkRight)
				{
					Polygon right = new Polygon(new[]
					{
						new Vec3(a.X - perp.X * (halfWidth + sidewalkWidth), 0, a.Z - perp.Z * (halfWidth + sidewalkWidth)),
						new Vec3(a.X - perp.X * halfWidth, 0, a.Z - perp.Z * halfWidth),
						new Vec3(b.X - perp.X * halfWidth, 0, b.Z - perp.Z * halfWidth),
						new Vec3(b.X - perp.X * (halfWidth + sidewalkWidth), 0, b.Z - perp.Z * (halfWidth + sidewalkWidth)),
					}).EnsureCcw();
					WritePrismSolid(sw, nextId++, right, segmentSidewalkTop, segmentBottomHeight, palette.Wall, palette.Wall, palette.Ground, unitsPerMeter, ref solidCount);
				}
			}
		}
	}

	private static void WritePrismSolid(
		StreamWriter sw,
		long solidId,
		Polygon polygon,
		double topHeight,
		double bottomHeight,
		string topMaterial,
		string sideMaterial,
		string bottomMaterial,
		double unitsPerMeter,
		ref int solidCount)
	{
		Polygon? cleaned = SimplifyVmfPolygon(polygon, unitsPerMeter);
		if (cleaned is null)
			return;

		// Local footprints are CCW in X/Z, but the exported Hammer Y axis points north.
		// Reverse the ring so caps and walls all keep outward-pointing normals.
		Polygon outline = cleaned.Reversed();

		sw.Write("solid\n{\n");
		sw.Write($"\t\"id\" \"{solidId}\"\n");

		// A convex brush face is a single plane; triangulating a cap would emit duplicate planes.
		WriteCapSide(sw, outline, topHeight, topMaterial, upward: true, unitsPerMeter);
		WriteCapSide(sw, outline, bottomHeight, bottomMaterial, upward: false, unitsPerMeter);

		// Side faces
		for (int i = 0; i < outline.Count; i++)
		{
			Vec3 a = outline.At(i);
			Vec3 b = outline.At(i + 1);
			Vec3 v1 = ExportHelpers.ToMapCoordinates(a, bottomHeight, unitsPerMeter);
			Vec3 v2 = ExportHelpers.ToMapCoordinates(b, bottomHeight, unitsPerMeter);
			Vec3 v3 = ExportHelpers.ToMapCoordinates(b, topHeight, unitsPerMeter);
			Vec3 uaxis = new Vec3(v2.X - v1.X, v2.Y - v1.Y, 0).Normalized();
			WriteBuildingSide(sw, v1, v2, v3, uaxis, sideMaterial);
		}

		solidCount++;
		sw.Write("}\n");
	}

	private static void ExportVegetationSolids(
		StreamWriter sw,
		MapLayout layout,
		MapOptions options,
		TargetProfile profile,
		MaterialPalette palette,
		double unitsPerMeter,
		ref long nextId,
		ref int solidCount)
	{
		if (layout.Vegetation.Count == 0)
			return;

		foreach (PlacedVegetation veg in layout.Vegetation)
		{
			switch (veg.Type)
			{
				case VegetationType.Tree:
					// Trees are exported as top-level point entities.
					break;

				case VegetationType.Forest:
				case VegetationType.Wood:
					if (veg.Footprint != null)
						ExportVegetationSolid(sw, veg, palette, unitsPerMeter, 0.05, ref nextId, ref solidCount);
					break;

				case VegetationType.Grass:
				case VegetationType.Meadow:
					if (veg.Footprint != null)
						ExportVegetationSolid(sw, veg, palette, unitsPerMeter, 0.02, ref nextId, ref solidCount);
					break;

				case VegetationType.Scrub:
				case VegetationType.Heath:
					if (veg.Footprint != null)
						ExportVegetationSolid(sw, veg, palette, unitsPerMeter, 0.03, ref nextId, ref solidCount);
					break;
			}
		}
	}

	private static void ExportTreeEntities(
		StreamWriter sw,
		MapLayout layout,
		double unitsPerMeter,
		ref long nextId,
		ref int entityCount)
	{
		foreach (PlacedVegetation veg in layout.Vegetation)
		{
			if (veg.Type != VegetationType.Tree)
				continue;

			ExportTreeEntity(sw, veg, nextId++, unitsPerMeter);
			entityCount++;
		}
	}

	private static void ExportTreeEntity(StreamWriter sw, PlacedVegetation veg, long entityId, double unitsPerMeter)
	{
		// Use a standard Source tree model
		string model = "models/props_foliage/tree_deciduous_01a.mdl";
		Vec3 origin = ExportHelpers.ToMapCoordinates(veg.Position, veg.GroundHeightMeters, unitsPerMeter);

		sw.Write("entity\n{\n");
		sw.Write($"\t\"id\" \"{entityId}\"\n");
		sw.Write("\t\"classname\" \"prop_static\"\n");
		sw.Write($"\t\"model\" \"{model}\"\n");
		sw.Write($"\t\"origin\" \"{origin}\"\n");
		sw.Write("\t\"angles\" \"0 0 0\"\n");
		sw.Write("\t\"solid\" \"0\"\n");
		sw.Write("\t\"rendermode\" \"0\"\n");
		sw.Write("\t\"renderamt\" \"255\"\n");
		sw.Write("\t\"rendercolor\" \"255 255 255\"\n");
		sw.Write("\t\"renderfx\" \"0\"\n");
		sw.Write("\t\"disableshadows\" \"0\"\n");
		sw.Write("\t\"disablereceiveshadows\" \"0\"\n");
		sw.Write("\t\"ignorenormals\" \"0\"\n");
		sw.Write("\t\"enablephysics\" \"0\"\n");
		sw.Write("\t\"debris_type\" \"0\"\n");
		sw.Write("\t\"physdamagescale\" \"1\"\n");
		sw.Write("\t\"max_angular_dampening\" \"1\"\n");
		sw.Write("\t\"spawnflags\" \"0\"\n");
		sw.Write("}\n");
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

	private static void WriteRibbonSolid(
		StreamWriter sw,
		Vec3[] centerline,
		double width,
		double lateralOffset,
		double bottomHeight,
		double topHeight,
		string topMaterial,
		string sideMaterial,
		double unitsPerMeter,
		ref long nextId,
		ref int solidCount,
		IReadOnlyList<double>? groundProfile = null)
	{
		if (centerline.Length < 2 || width <= 0)
			return;
		double halfWidth = width * 0.5;
		for (int i = 0; i < centerline.Length - 1; i++)
		{
			Polygon corners = RibbonCorners(centerline[i], centerline[i + 1], halfWidth, lateralOffset);
			// One ground height per span keeps a rail/wall ribbon following the sampled slope
			// without splitting the brush into four mismatched planes.
			double ground = groundProfile is not null && groundProfile.Count > i + 1
				? (groundProfile[i] + groundProfile[i + 1]) * 0.5
				: 0;
			WritePrismSolid(sw, nextId++, corners, topHeight + ground, bottomHeight + ground, topMaterial, sideMaterial, sideMaterial, unitsPerMeter, ref solidCount);
		}
	}

	private static void WritePrismFootprintSolid(
		StreamWriter sw,
		Polygon footprint,
		double bottomHeight,
		double topHeight,
		string topMaterial,
		string sideMaterial,
		string bottomMaterial,
		double unitsPerMeter,
		ref long nextId,
		ref int solidCount)
	{
		Polygon? normalized = SimplifyVmfPolygon(footprint, unitsPerMeter);
		if (normalized is null)
			return;
		IReadOnlyList<Polygon> parts = normalized.IsConvex() ? [normalized] : ConvexPartitioner.Partition(normalized);
		foreach (Polygon rawPart in parts)
		{
			Polygon? part = SimplifyVmfPolygon(rawPart, unitsPerMeter);
			if (part is not null)
				WritePrismSolid(sw, nextId++, part, topHeight, bottomHeight, topMaterial, sideMaterial, bottomMaterial, unitsPerMeter, ref solidCount);
		}
	}

	private static void WriteLocalBoxSolid(
		StreamWriter sw,
		Vec3 center,
		double bottomMeters,
		double sizeXMeters,
		double sizeZMeters,
		double heightMeters,
		string material,
		double unitsPerMeter,
		ref long nextId,
		ref int solidCount,
		double yawRadians = 0)
	{
		if (Math.Abs(yawRadians) > 1e-9)
		{
			double yawHalfX = sizeXMeters * 0.5;
			double yawHalfZ = sizeZMeters * 0.5;
			double cos = Math.Cos(yawRadians);
			double sin = Math.Sin(yawRadians);
			Vec3 Corner(double x, double z) => new(center.X + x * cos - z * sin, 0, center.Z + x * sin + z * cos);
			Polygon corners = new Polygon(new[]
			{
				Corner(yawHalfX, yawHalfZ), Corner(-yawHalfX, yawHalfZ), Corner(-yawHalfX, -yawHalfZ), Corner(yawHalfX, -yawHalfZ)
			}).EnsureCcw();
			double yawBaseMeters = center.Y + bottomMeters;
			WritePrismSolid(sw, nextId++, corners, yawBaseMeters + heightMeters, yawBaseMeters, material, material, material, unitsPerMeter, ref solidCount);
			return;
		}

		Vec3 mapCenter = ExportHelpers.ToMapCoordinates(center, 0, unitsPerMeter);
		double baseMeters = center.Y + bottomMeters;
		double hx = sizeXMeters * unitsPerMeter * 0.5;
		double hy = sizeZMeters * unitsPerMeter * 0.5;
		var bbmin = new Vec3(mapCenter.X - hx, mapCenter.Y - hy, baseMeters * unitsPerMeter);
		var bbmax = new Vec3(mapCenter.X + hx, mapCenter.Y + hy, (baseMeters + heightMeters) * unitsPerMeter);
		WriteBoxSolid(sw, nextId++, bbmin, bbmax, material);
		solidCount++;
	}

	/// <summary>Exports the newer import layers as world solids inside worldspawn.</summary>
	private static void ExportLayerFeatureSolids(
		StreamWriter sw,
		MapLayout layout,
		MaterialPalette palette,
		double unitsPerMeter,
		ref long nextId,
		ref int solidCount)
	{
		foreach (PlacedWaterBody water in layout.WaterBodies)
		{
			// Source treats a solid as water only when all its faces use the water material.
			if (water.Footprint is not null)
				WritePrismFootprintSolid(sw, water.Footprint, water.GroundHeightMeters - 0.2, water.SurfaceHeightMeters, palette.Water, palette.Water, palette.Water, unitsPerMeter, ref nextId, ref solidCount);
			if (water.Centerline is not null)
				WriteRibbonSolid(sw, water.Centerline, water.Width, 0, -0.2, 0.02, palette.Water, palette.Water, unitsPerMeter, ref nextId, ref solidCount, water.GroundProfileMeters);
		}

		foreach (PlacedLanduse area in layout.Landuse)
		{
			string topMaterial = area.Source.IsGrassSurface ? palette.Grass
				: area.Source.IsPavedSurface ? palette.Road
				: palette.Ground;
			string sideMaterial = area.Source.IsGrassSurface ? palette.Ground : palette.Wall;
			WritePrismFootprintSolid(sw, area.Footprint, -0.05, 0.04, topMaterial, sideMaterial, palette.Ground, unitsPerMeter, ref nextId, ref solidCount);
		}

		foreach (PlacedRailway railway in layout.Railways)
		{
			double halfGauge = railway.GaugeMeters * 0.5;
			if (MapExporter.HasTrackBed(railway.Source.RailwayType))
				WriteRibbonSolid(sw, railway.Centerline, RealisticDimensions.RailwayBallastWidthMeters(railway.GaugeMeters, railway.Source.RailwayType), 0, -0.14, 0.06, palette.RailBed, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, railway.GroundProfileMeters);
			// Reference: rail Р65 height 0.18 m above ballast top (0.06 m).
			WriteRibbonSolid(sw, railway.Centerline, 0.12, halfGauge, 0.06, 0.24, palette.RailSteel, palette.RailSteel, unitsPerMeter, ref nextId, ref solidCount, railway.GroundProfileMeters);
			WriteRibbonSolid(sw, railway.Centerline, 0.12, -halfGauge, 0.06, 0.24, palette.RailSteel, palette.RailSteel, unitsPerMeter, ref nextId, ref solidCount, railway.GroundProfileMeters);
		}

		foreach (PlacedBarrier barrier in layout.Barriers)
			WriteRibbonSolid(sw, barrier.Centerline, 0.3, 0, 0, barrier.HeightMeters, palette.Fence, palette.Fence, unitsPerMeter, ref nextId, ref solidCount, barrier.GroundProfileMeters);

		foreach (PlacedPowerLine line in layout.PowerLines)
			WriteRibbonSolid(sw, line.Centerline, 0.08, 0, line.HeightMeters - 0.08, line.HeightMeters, palette.Roof, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, line.GroundProfileMeters);

		foreach (PlacedBoundary boundary in layout.Boundaries)
			// Administrative boundaries are painted lines on the ground, not walls.
			WriteRibbonSolid(sw, boundary.Centerline, 0.35, 0, -0.03, 0.03, palette.Fence, palette.Fence, unitsPerMeter, ref nextId, ref solidCount);

		foreach (PlacedRoute route in layout.Routes)
			foreach (Vec3[] segment in route.Segments)
				WriteRibbonSolid(sw, segment, 1.2, 0, 0.12, 0.2, palette.Route, palette.Route, unitsPerMeter, ref nextId, ref solidCount);

		foreach (PlacedIndoorPassage passage in layout.IndoorPassages)
		{
			WriteRibbonSolid(sw, passage.Centerline, passage.WidthMeters, 0, -0.05, 0.06, palette.Ceiling, palette.Wall, unitsPerMeter, ref nextId, ref solidCount);
			double half = passage.WidthMeters * 0.5;
			WriteRibbonSolid(sw, passage.Centerline, 0.24, half, 0, 2.8, palette.Wall, palette.Wall, unitsPerMeter, ref nextId, ref solidCount);
			WriteRibbonSolid(sw, passage.Centerline, 0.24, -half, 0, 2.8, palette.Wall, palette.Wall, unitsPerMeter, ref nextId, ref solidCount);
			// Ceiling slab encloses the corridor as in the .map exporter.
			WriteRibbonSolid(sw, passage.Centerline, passage.WidthMeters + 0.24, 0, 2.8, 3.0, palette.Wall, palette.Ceiling, unitsPerMeter, ref nextId, ref solidCount);
		}

		foreach (PlacedIndoorArea area in layout.IndoorAreas)
			WritePrismFootprintSolid(sw, area.Footprint, area.LevelMeters - 0.1, area.LevelMeters + 0.06, palette.Ceiling, palette.Wall, palette.Wall, unitsPerMeter, ref nextId, ref solidCount);

		foreach (PlacedPoint point in layout.Points)
		{
			double? direction = MapExporter.ResolvePointDirection(point, layout);
			ExportPointPropSolid(sw, point.Source, point.Position, point.GroundHeightMeters, direction, palette, unitsPerMeter, ref nextId, ref solidCount);
		}

		foreach (PlacedRestriction restriction in layout.Restrictions)
			ExportSignPostSolid(sw, restriction.Position, restriction.GroundHeightMeters, palette, unitsPerMeter, ref nextId, ref solidCount);
	}

	private static void ExportSignPostSolid(
		StreamWriter sw,
		Vec3 position,
		double groundMeters,
		MaterialPalette palette,
		double unitsPerMeter,
		ref long nextId,
		ref int solidCount,
		double yawRadians = 0)
	{
		// Reference: sign pole 3.5 m, sign bottom edge 2.2 m above road, type II plate 0.7 m.
		var pos = new Vec3(position.X, groundMeters, position.Z);
		WriteLocalBoxSolid(sw, pos, 0, 0.12, 0.12, 3.5, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, yawRadians);
		WriteLocalBoxSolid(sw, pos, 2.2, 0.7, 0.08, 0.7, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, yawRadians);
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

	private static void ExportPointPropSolid(
		StreamWriter sw,
		OsmPointFeature point,
		Vec3 pos,
		double groundMeters,
		double? direction,
		MaterialPalette palette,
		double unitsPerMeter,
		ref long nextId,
		ref int solidCount)
	{
		pos = new Vec3(pos.X, groundMeters, pos.Z);
		// Same convention as MapExporter: signs/signals span across the way, shelters run along it.
		double acrossYaw = direction is null ? 0 : direction.Value - Math.PI * 0.5;
		double alongYaw = direction ?? 0;
		switch (point.Kind)
		{
			case OsmPointKind.TrafficSignals:
				// 5 m mast with the signal head centred at driver eye height (~4.2 m).
				WriteLocalBoxSolid(sw, pos, 0, 0.18, 0.18, 5.0, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
				WriteLocalBoxSolid(sw, pos, 3.65, 0.4, 0.3, 1.1, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
				break;
			case OsmPointKind.Crossing:
				for (int i = -1; i <= 1; i++)
				{
					Vec3 stripe = RotateLocalOffset(pos, i * 1.5, 0, acrossYaw);
					// Reference: zebra crossing width 4 m.
					WriteLocalBoxSolid(sw, stripe, 0.12, 0.5, 4.0, 0.04, palette.Ceiling, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
				}
				if (point.CrossingIsland)
					WriteLocalBoxSolid(sw, pos, 0.12, 2.4, 1.0, 0.18, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
				if (point.Kerb is "raised" or "lowered" or "flush")
				{
					double curb = RealisticDimensions.CurbHeightFor(point.Kerb);
					if (curb > 0.05)
					{
						WriteLocalBoxSolid(sw, RotateLocalOffset(pos, 2.45, 0, acrossYaw), 0.12, 0.2, 4.0, curb, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
						WriteLocalBoxSolid(sw, RotateLocalOffset(pos, -2.45, 0, acrossYaw), 0.12, 0.2, 4.0, curb, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
					}
				}
				break;
			case OsmPointKind.GiveWay:
			case OsmPointKind.StopSign:
			case OsmPointKind.RestrictionSign:
				ExportSignPostSolid(sw, pos, groundMeters, palette, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
				break;
			case OsmPointKind.BusStop:
			case OsmPointKind.TramStop:
				WriteLocalBoxSolid(sw, pos, 0, 4.0, 1.4, 0.18, palette.Ground, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				WriteLocalBoxSolid(sw, pos, 2.5, 4.4, 1.8, 0.1, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				WriteLocalBoxSolid(sw, RotateLocalOffset(pos, -1.8, 0, alongYaw), 0, 0.12, 0.12, 2.5, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				WriteLocalBoxSolid(sw, RotateLocalOffset(pos, 1.8, 0, alongYaw), 0, 0.12, 0.12, 2.5, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				break;
			case OsmPointKind.RailwayCrossing:
				WriteLocalBoxSolid(sw, pos, 0, 0.15, 0.15, 3.4, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
				WriteLocalBoxSolid(sw, pos, 2.9, 1.2, 0.08, 0.3, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
				// Barrier arm at car-window height, reaching across the lane.
				WriteLocalBoxSolid(sw, pos, 1.05, 3.2, 0.08, 0.3, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
				break;
			case OsmPointKind.RailwaySwitch:
				WriteLocalBoxSolid(sw, pos, 0, 0.6, 0.6, 0.8, palette.RailSteel, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
				break;
			case OsmPointKind.Gate:
				WriteLocalBoxSolid(sw, pos, 0, 0.3, 0.3, 2.2, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
				break;
			case OsmPointKind.Pole:
				WriteLocalBoxSolid(sw, pos, 0, 0.25, 0.25, 8, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
				WriteLocalBoxSolid(sw, pos, 7.1, 1.8, 0.15, 0.15, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
				break;
			case OsmPointKind.Entrance:
				WriteLocalBoxSolid(sw, pos, 0.02, 1.4, 0.4, 0.08, palette.Ceiling, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
				break;
			case OsmPointKind.Bench:
			{
				double halfLength = RealisticDimensions.BenchLengthMeters * 0.5;
				double seatTop = RealisticDimensions.BenchSeatHeightMeters - RealisticDimensions.BenchSeatThicknessMeters;
				WriteLocalBoxSolid(sw, pos, seatTop, RealisticDimensions.BenchLengthMeters, RealisticDimensions.BenchDepthMeters, RealisticDimensions.BenchSeatThicknessMeters, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				Vec3 back = RotateLocalOffset(pos, 0, (-RealisticDimensions.BenchDepthMeters + RealisticDimensions.BenchBackThicknessMeters) * 0.5, alongYaw) with { Y = groundMeters };
				WriteLocalBoxSolid(sw, back, RealisticDimensions.BenchSeatHeightMeters, RealisticDimensions.BenchLengthMeters, RealisticDimensions.BenchBackThicknessMeters, RealisticDimensions.BenchBackHeightMeters - RealisticDimensions.BenchSeatHeightMeters, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				foreach (double side in new[] { -halfLength + 0.1, halfLength - 0.1 })
				{
					Vec3 frame = RotateLocalOffset(pos, side, 0, alongYaw) with { Y = groundMeters };
					WriteLocalBoxSolid(sw, frame, 0, 0.08, RealisticDimensions.BenchDepthMeters, seatTop, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				}
				break;
			}
			case OsmPointKind.Cafe:
			{
				double tableTop = RealisticDimensions.CafeTableHeightMeters - RealisticDimensions.CafeTableTopThicknessMeters;
				double parasolBottom = RealisticDimensions.CafeParasolHeightMeters - RealisticDimensions.CafeParasolThicknessMeters;
				WriteLocalBoxSolid(sw, pos, tableTop, RealisticDimensions.CafeTableSizeMeters, RealisticDimensions.CafeTableSizeMeters, RealisticDimensions.CafeTableTopThicknessMeters, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				WriteLocalBoxSolid(sw, pos, 0, RealisticDimensions.CafePoleSizeMeters, RealisticDimensions.CafePoleSizeMeters, parasolBottom, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				WriteLocalBoxSolid(sw, pos, parasolBottom, RealisticDimensions.CafeParasolDiameterMeters, RealisticDimensions.CafeParasolDiameterMeters, RealisticDimensions.CafeParasolThicknessMeters, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				break;
			}
			case OsmPointKind.Memorial:
				WriteLocalBoxSolid(sw, pos, 0, RealisticDimensions.MemorialBaseLengthMeters, RealisticDimensions.MemorialBaseDepthMeters, RealisticDimensions.MemorialBaseHeightMeters, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				WriteLocalBoxSolid(sw, pos, RealisticDimensions.MemorialBaseHeightMeters, RealisticDimensions.MemorialSteleWidthMeters, RealisticDimensions.MemorialSteleDepthMeters, RealisticDimensions.MemorialSteleHeightMeters, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				break;
			case OsmPointKind.Artwork:
				WriteLocalBoxSolid(sw, pos, 0, RealisticDimensions.ArtworkPedestalSizeMeters, RealisticDimensions.ArtworkPedestalSizeMeters, RealisticDimensions.ArtworkPedestalHeightMeters, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				WriteLocalBoxSolid(sw, pos, RealisticDimensions.ArtworkPedestalHeightMeters, RealisticDimensions.ArtworkSculptureSizeMeters, RealisticDimensions.ArtworkSculptureSizeMeters, RealisticDimensions.ArtworkSculptureHeightMeters, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				break;
			case OsmPointKind.Toilets:
				WriteLocalBoxSolid(sw, pos, 0, RealisticDimensions.ToiletKioskSizeMeters, RealisticDimensions.ToiletKioskSizeMeters, RealisticDimensions.ToiletKioskHeightMeters, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				WriteLocalBoxSolid(sw, pos, RealisticDimensions.ToiletKioskHeightMeters, RealisticDimensions.ToiletKioskRoofSizeMeters, RealisticDimensions.ToiletKioskRoofSizeMeters, RealisticDimensions.ToiletKioskRoofThicknessMeters, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				break;
			case OsmPointKind.WasteBin:
				WriteLocalBoxSolid(sw, pos, 0, RealisticDimensions.WasteBinSizeMeters, RealisticDimensions.WasteBinSizeMeters, RealisticDimensions.WasteBinHeightMeters, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				break;
			case OsmPointKind.ShopSign:
				WriteLocalBoxSolid(sw, pos, 0, 0.08, 0.08, RealisticDimensions.ShopSignPoleHeightMeters, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				WriteLocalBoxSolid(sw, pos, RealisticDimensions.ShopSignPlateBottomMeters, RealisticDimensions.ShopSignPlateWidthMeters, RealisticDimensions.ShopSignPlateThicknessMeters, RealisticDimensions.ShopSignPlateHeightMeters, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				break;
			case OsmPointKind.ParkSign:
			{
				double halfWidth = RealisticDimensions.ParkBoardWidthMeters * 0.5 - 0.1;
				foreach (double side in new[] { -halfWidth, halfWidth })
				{
					Vec3 post = RotateLocalOffset(pos, side, 0, alongYaw) with { Y = groundMeters };
					WriteLocalBoxSolid(sw, post, 0, 0.08, 0.08, RealisticDimensions.ParkPostHeightMeters, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				}
				WriteLocalBoxSolid(sw, pos, RealisticDimensions.ParkBoardBottomMeters, RealisticDimensions.ParkBoardWidthMeters, RealisticDimensions.ParkBoardThicknessMeters, RealisticDimensions.ParkBoardHeightMeters, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				break;
			}
			case OsmPointKind.StopPosition:
				WriteLocalBoxSolid(sw, pos, 0, 0.08, 0.08, RealisticDimensions.StopPoleHeightMeters, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				WriteLocalBoxSolid(sw, pos, RealisticDimensions.StopPoleHeightMeters - RealisticDimensions.StopFlagSizeMeters - 0.1, RealisticDimensions.StopFlagSizeMeters, 0.06, RealisticDimensions.StopFlagSizeMeters, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				break;
			case OsmPointKind.Bollard:
				WriteLocalBoxSolid(sw, pos, 0, RealisticDimensions.BollardDiameterMeters, RealisticDimensions.BollardDiameterMeters, RealisticDimensions.BollardHeightMeters, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				break;
			case OsmPointKind.Block:
				WriteLocalBoxSolid(sw, pos, 0, RealisticDimensions.BlockLengthMeters, RealisticDimensions.BlockDepthMeters, RealisticDimensions.BlockHeightMeters, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				break;
			case OsmPointKind.Kerb:
				WriteLocalBoxSolid(sw, pos, 0, RealisticDimensions.KerbLengthMeters, RealisticDimensions.KerbWidthMeters, RealisticDimensions.KerbHeightMeters, palette.Wall, unitsPerMeter, ref nextId, ref solidCount, alongYaw);
				break;
			default:
			{
				IReadOnlyList<PointPropPart> parts = PointPropBuilder.Build(point);
				if (parts.Count == 0)
				{
					WriteLocalBoxSolid(sw, pos, 0, 0.4, 0.4, 1.0, palette.Roof, unitsPerMeter, ref nextId, ref solidCount, acrossYaw);
					break;
				}
				foreach (PointPropPart part in parts)
				{
					double yaw = part.Across ? acrossYaw : alongYaw;
					Vec3 center = RotateLocalOffset(pos, part.LocalX, part.LocalZ, yaw) with { Y = groundMeters };
					WriteLocalBoxSolid(sw, center, part.BottomMeters, part.SizeXMeters, part.SizeZMeters, part.HeightMeters, PointMaterialForSlot(palette, part.Slot), unitsPerMeter, ref nextId, ref solidCount, yaw);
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

	private static void ExportVegetationSolid(
		StreamWriter sw,
		PlacedVegetation veg,
		MaterialPalette palette,
		double unitsPerMeter,
		double topOffset,
		ref long nextId,
		ref int solidCount)
	{
		if (veg.Footprint == null)
			return;

		const double thickness = 0.1;
		bool grassLike = veg.Type is VegetationType.Grass or VegetationType.Meadow or VegetationType.Scrub or VegetationType.Heath;
		string topMaterial = grassLike ? palette.Grass : palette.Ground;
		string sideMaterial = grassLike ? palette.Ground : palette.Wall;
		Polygon footprint = veg.Footprint.EnsureCcw();
		IReadOnlyList<Polygon> parts = footprint.IsConvex() ? [footprint] : ConvexPartitioner.Partition(footprint);
		double ground = veg.GroundHeightMeters;
		foreach (Polygon part in parts)
		{
			WritePrismSolid(sw, nextId++, part, ground + topOffset, ground + topOffset - thickness, topMaterial, sideMaterial, palette.Ground, unitsPerMeter, ref solidCount);
		}
	}
}
