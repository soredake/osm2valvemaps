namespace Osm2ValveMaps.Core;

/// <summary>Wavefront OBJ + MTL exporter (Y-up, metres scaled by the map scale).</summary>
public static class ObjExporter
{
	public sealed record ObjExportResult(int Vertices, int Faces, int Buildings);

	public static ObjExportResult Export(
		string objPath,
		MapLayout layout,
		MapOptions options,
		CancellationToken cancellationToken = default,
		string? contentBaseName = null)
	{
		cancellationToken.ThrowIfCancellationRequested();
		ArgumentNullException.ThrowIfNull(layout);
		ArgumentNullException.ThrowIfNull(options);
		options.Validate();

		double unitsPerMeter = options.UnitsPerMeter;
		string mtlPath = Path.ChangeExtension(objPath, ".mtl");
		string materialLibrary = (contentBaseName ?? Path.GetFileNameWithoutExtension(objPath)) + ".mtl";
		string objectName = contentBaseName ?? Path.GetFileNameWithoutExtension(objPath);

		using (StreamWriter mtl = ExportHelpers.CreateWriter(mtlPath))
		{
			mtl.Write("newmtl roof_mat\n");
			mtl.Write("Ka 0.2 0.2 0.2\nKd 0.72 0.72 0.72\nKs 0 0 0\nNs 10\nd 1\nillum 1\n\n");
			mtl.Write("newmtl wall_mat\n");
			mtl.Write("Ka 0.2 0.2 0.2\nKd 0.78 0.72 0.64\nKs 0 0 0\nNs 10\nd 1\nillum 1\n");
			mtl.Write("newmtl road_mat\n");
			mtl.Write("Ka 0.2 0.2 0.2\nKd 0.35 0.35 0.36\nKs 0 0 0\nNs 10\nd 1\nillum 1\n\n");
			mtl.Write("newmtl ground_mat\n");
			mtl.Write("Ka 0.2 0.2 0.2\nKd 0.55 0.52 0.45\nKs 0 0 0\nNs 10\nd 1\nillum 1\n\n");
			mtl.Write("newmtl water_mat\n");
			mtl.Write("Ka 0.2 0.25 0.3\nKd 0.15 0.35 0.65\nKs 0.4 0.4 0.4\nNs 40\nd 1\nillum 1\n\n");
			mtl.Write("newmtl grass_mat\n");
			mtl.Write("Ka 0.2 0.2 0.2\nKd 0.3 0.55 0.25\nKs 0 0 0\nNs 10\nd 1\nillum 1\n\n");
			mtl.Write("newmtl rail_mat\n");
			mtl.Write("Ka 0.2 0.2 0.2\nKd 0.3 0.28 0.26\nKs 0 0 0\nNs 10\nd 1\nillum 1\n\n");
			mtl.Write("newmtl steel_mat\n");
			mtl.Write("Ka 0.3 0.3 0.3\nKd 0.7 0.7 0.72\nKs 0.8 0.8 0.8\nNs 60\nd 1\nillum 1\n\n");
			mtl.Write("newmtl fence_mat\n");
			mtl.Write("Ka 0.2 0.2 0.2\nKd 0.6 0.55 0.48\nKs 0 0 0\nNs 10\nd 1\nillum 1\n\n");
			mtl.Write("newmtl route_mat\n");
			mtl.Write("Ka 0.2 0.2 0.2\nKd 0.85 0.45 0.1\nKs 0 0 0\nNs 10\nd 1\nillum 1\n\n");
			mtl.Write("newmtl trunk_mat\n");
			mtl.Write("Ka 0.2 0.2 0.2\nKd 0.4 0.28 0.18\nKs 0 0 0\nNs 10\nd 1\nillum 1\n\n");
			mtl.Write("newmtl leaf_mat\n");
			mtl.Write("Ka 0.2 0.2 0.2\nKd 0.25 0.5 0.2\nKs 0 0 0\nNs 10\nd 1\nillum 1\n\n");
			mtl.Write("newmtl ceiling_mat\n");
			mtl.Write("Ka 0.2 0.2 0.2\nKd 0.85 0.85 0.83\nKs 0 0 0\nNs 10\nd 1\nillum 1\n");
		}

		using StreamWriter sw = ExportHelpers.CreateWriter(objPath);
		if (ExportHelpers.SourceNameComment(options.SourceDisplayName, "# Name: ") is string nameComment)
			sw.Write(nameComment);
		sw.Write($"mtllib {materialLibrary}\n");
		sw.Write($"o {objectName}\n\n");

		long vertexCount = 0;
		int faceCount = 0;

		foreach (PlacedBuilding building in layout.Buildings)
		{
			cancellationToken.ThrowIfCancellationRequested();
			var extent = BuildingVerticalExtent.Resolve(building.Height, building.MinHeight);
			double bottomMeters = extent.BottomMeters + building.GroundHeightMeters;
			double topMeters = extent.TopMeters + building.GroundHeightMeters;
			bool pitched = RoofGeometry.IsPitched(building.Source.RoofShape);
			double footprintRoofHeight = pitched ? RoofGeometry.HeightMeters(building, building.Footprint) : 0;
			double wallTopMeters = pitched
				? RoofGeometry.EaveTopMeters(building.Source, bottomMeters, topMeters, footprintRoofHeight)
				: topMeters;

			// Flat roof: reverse the counter-clockwise X/Z order so the face normal points +Y.
			sw.Write("usemtl roof_mat\ns off\n");
			foreach (Polygon part in building.Parts)
			{
				long first = vertexCount + 1;
				for (int k = part.Count - 1; k >= 0; k--)
				{
					Vec3 vertex = ExportHelpers.ToObjCoordinates(part.At(k), wallTopMeters, unitsPerMeter);
					sw.Write($"v {vertex}\n");
					vertexCount++;
				}
				WriteFace(sw, first, part.Count);
				faceCount++;
			}

			// Bottom at min_height (or ground level): counter-clockwise X/Z order gives a downward normal.
			foreach (Polygon part in building.Parts)
			{
				long first = vertexCount + 1;
				for (int k = 0; k < part.Count; k++)
				{
					Vec3 vertex = ExportHelpers.ToObjCoordinates(part.At(k), bottomMeters, unitsPerMeter);
					sw.Write($"v {vertex}\n");
					vertexCount++;
				}
				WriteFace(sw, first, part.Count);
				faceCount++;
			}

			// Walls follow the original footprint ring; the vertex order faces outward.
			sw.Write("usemtl wall_mat\ns off\n");
			Polygon footprint = building.Footprint;
			for (int j = 0; j < footprint.Count; j++)
			{
				Vec3 a = footprint.At(j);
				Vec3 b = footprint.At(j + 1);
				long first = vertexCount + 1;
				sw.Write($"v {ExportHelpers.ToObjCoordinates(a, wallTopMeters, unitsPerMeter)}\n");
				sw.Write($"v {ExportHelpers.ToObjCoordinates(b, wallTopMeters, unitsPerMeter)}\n");
				sw.Write($"v {ExportHelpers.ToObjCoordinates(b, bottomMeters, unitsPerMeter)}\n");
				sw.Write($"v {ExportHelpers.ToObjCoordinates(a, bottomMeters, unitsPerMeter)}\n");
				vertexCount += 4;
				sw.Write($"f {first} {first + 1} {first + 2} {first + 3}\n");
				faceCount++;
			}

			if (pitched)
			{
				sw.Write("usemtl roof_mat\ns off\n");
				foreach (Polygon part in building.Parts)
				{
					double roofHeight = RoofGeometry.HeightMeters(building, part);
					if (roofHeight <= 0 || part.Count < 3)
						continue;
					double eaveMeters = RoofGeometry.EaveTopMeters(building.Source, bottomMeters, topMeters, roofHeight);
					var points = new Vec3[part.Count];
					for (int i = 0; i < part.Count; i++)
						points[i] = part.At(i);
					Vec3 apexLocal = RoofGeometry.Apex(points);
					Vec3 apex = ExportHelpers.ToObjCoordinates(apexLocal, eaveMeters + roofHeight, unitsPerMeter);
					for (int j = 0; j < part.Count; j++)
					{
						Vec3 a = part.At(j);
						Vec3 b = part.At(j + 1);
						long first = vertexCount + 1;
						sw.Write($"v {ExportHelpers.ToObjCoordinates(a, eaveMeters, unitsPerMeter)}\n");
						sw.Write($"v {apex}\n");
						sw.Write($"v {ExportHelpers.ToObjCoordinates(b, eaveMeters, unitsPerMeter)}\n");
						vertexCount += 3;
						sw.Write($"f {first} {first + 1} {first + 2}\n");
						faceCount++;
					}
				}
			}

			sw.Write("\n");
		}

		ExportLayerFeatures(sw, layout, unitsPerMeter, ref vertexCount, ref faceCount);

		return new ObjExportResult((int)Math.Min(vertexCount, int.MaxValue), faceCount, layout.Buildings.Count);
	}

	/// <summary>Exports roads, vegetation and the newer import layers as OBJ prisms.</summary>
	private static void ExportLayerFeatures(StreamWriter sw, MapLayout layout, double unitsPerMeter, ref long vertexCount, ref int faceCount)
	{
		const string topMark = "s off\n";

		foreach (PlacedRoad road in layout.Roads)
		{
			double roadTop = road.IsTunnel
				? RealisticDimensions.TunnelRoadSurfaceDepthMeters
				: RealisticDimensions.RoadSurfaceHeightMeters + road.VerticalOffsetMeters;
			WriteRibbonObj(sw, road.Centerline, road.Width, 0,
				roadTop - RealisticDimensions.RoadThicknessMeters, roadTop,
				"road_mat", "road_mat", unitsPerMeter, ref vertexCount, ref faceCount,
				road.GroundProfileMeters);
			if (road.IsTunnel)
			{
				const double wallThickness = 0.3;
				double ceilingBottom = roadTop + RealisticDimensions.TunnelHeadroomMeters;
				double ceilingTop = ceilingBottom + RealisticDimensions.RoadThicknessMeters;
				double outer = road.Width * 0.5 + wallThickness;
				WriteRibbonObj(sw, road.Centerline, road.Width + wallThickness * 2, 0,
					ceilingBottom, ceilingTop, "wall_mat", "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount,
					road.GroundProfileMeters);
				WriteRibbonObj(sw, road.Centerline, wallThickness * 2, outer - wallThickness,
					roadTop - RealisticDimensions.RoadThicknessMeters, ceilingTop, "wall_mat", "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount,
					road.GroundProfileMeters);
				WriteRibbonObj(sw, road.Centerline, wallThickness * 2, -(outer - wallThickness),
					roadTop - RealisticDimensions.RoadThicknessMeters, ceilingTop, "wall_mat", "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount,
					road.GroundProfileMeters);
			}
		}

		foreach (PlacedVegetation veg in layout.Vegetation)
		{
			switch (veg.Type)
			{
				case VegetationType.Tree:
					double height = RealisticDimensions.TreeHeightMeters(veg.Source.Height);
					WritePrismObj(sw, RegularPolygonObj(veg.Position, RealisticDimensions.TreeTrunkRadiusMeters(height), 8), veg.GroundHeightMeters, veg.GroundHeightMeters + height * RealisticDimensions.TreeTrunkHeightFraction, "trunk_mat", "trunk_mat", unitsPerMeter, ref vertexCount, ref faceCount);
					// Same crown shape as the MAP exporter.
					RealisticDimensions.TreeCrown crown = RealisticDimensions.TreeCrownFor(height);
					WriteFrustumObj(
						sw,
						RegularPolygonObj(veg.Position, crown.BottomRadiusMeters, 8),
						RegularPolygonObj(veg.Position, crown.TopRadiusMeters, 8),
						crown.BottomMeters + veg.GroundHeightMeters,
						crown.TopMeters + veg.GroundHeightMeters,
						"leaf_mat",
						unitsPerMeter,
						ref vertexCount,
						ref faceCount);
					break;
				case VegetationType.Forest:
				case VegetationType.Wood:
					if (veg.Footprint is not null)
						WritePrismObj(sw, veg.Footprint, veg.GroundHeightMeters - 0.05, veg.GroundHeightMeters + 0.05, "leaf_mat", "ground_mat", unitsPerMeter, ref vertexCount, ref faceCount);
					break;
				case VegetationType.Grass:
				case VegetationType.Meadow:
					if (veg.Footprint is not null)
						WritePrismObj(sw, veg.Footprint, veg.GroundHeightMeters - 0.05, veg.GroundHeightMeters + 0.04, "grass_mat", "ground_mat", unitsPerMeter, ref vertexCount, ref faceCount);
					break;
				default:
					if (veg.Footprint is not null)
						WritePrismObj(sw, veg.Footprint, veg.GroundHeightMeters - 0.05, veg.GroundHeightMeters + 0.05, "grass_mat", "ground_mat", unitsPerMeter, ref vertexCount, ref faceCount);
					break;
			}
		}

		foreach (PlacedWaterBody water in layout.WaterBodies)
		{
			if (water.Footprint is not null)
				WritePrismObj(sw, water.Footprint, water.GroundHeightMeters - 0.2, water.SurfaceHeightMeters, "water_mat", "ground_mat", unitsPerMeter, ref vertexCount, ref faceCount);
			if (water.Centerline is not null)
				WriteRibbonObj(sw, water.Centerline, water.Width, 0, -0.2, 0.02, "water_mat", "ground_mat", unitsPerMeter, ref vertexCount, ref faceCount, water.GroundProfileMeters);
		}

		foreach (PlacedLanduse area in layout.Landuse)
		{
			string topMaterial = area.Source.IsGrassSurface ? "grass_mat"
				: area.Source.IsPavedSurface ? "road_mat"
				: "ground_mat";
			WritePrismObj(sw, area.Footprint, area.GroundHeightMeters - 0.05, area.GroundHeightMeters + 0.04, topMaterial, "ground_mat", unitsPerMeter, ref vertexCount, ref faceCount);
		}

		foreach (PlacedRailway railway in layout.Railways)
		{
			double halfGauge = railway.GaugeMeters * 0.5;
			WriteRibbonObj(sw, railway.Centerline, RealisticDimensions.RailwayBallastWidthMeters(railway.GaugeMeters, railway.Source.RailwayType), 0, -0.14, 0.06, "rail_mat", "rail_mat", unitsPerMeter, ref vertexCount, ref faceCount, railway.GroundProfileMeters);
			// Reference: rail Р65 height 0.18 m above ballast top (0.06 m).
			WriteRibbonObj(sw, railway.Centerline, 0.12, halfGauge, 0.06, 0.24, "steel_mat", "steel_mat", unitsPerMeter, ref vertexCount, ref faceCount, railway.GroundProfileMeters);
			WriteRibbonObj(sw, railway.Centerline, 0.12, -halfGauge, 0.06, 0.24, "steel_mat", "steel_mat", unitsPerMeter, ref vertexCount, ref faceCount, railway.GroundProfileMeters);
		}

		foreach (PlacedBarrier barrier in layout.Barriers)
			WriteRibbonObj(sw, barrier.Centerline, 0.3, 0, 0, barrier.HeightMeters, "fence_mat", "fence_mat", unitsPerMeter, ref vertexCount, ref faceCount, barrier.GroundProfileMeters);

		foreach (PlacedPowerLine line in layout.PowerLines)
			WriteRibbonObj(sw, line.Centerline, 0.08, 0, line.HeightMeters - 0.08, line.HeightMeters, "steel_mat", "steel_mat", unitsPerMeter, ref vertexCount, ref faceCount, line.GroundProfileMeters);

		foreach (PlacedBoundary boundary in layout.Boundaries)
			// Administrative boundaries are painted lines on the ground, not walls.
			WriteRibbonObj(sw, boundary.Centerline, 0.35, 0, -0.03, 0.03, "fence_mat", "fence_mat", unitsPerMeter, ref vertexCount, ref faceCount);

		foreach (PlacedRoute route in layout.Routes)
			foreach (Vec3[] segment in route.Segments)
				WriteRibbonObj(sw, segment, 1.2, 0, 0.12, 0.2, "route_mat", "route_mat", unitsPerMeter, ref vertexCount, ref faceCount);

		foreach (PlacedIndoorPassage passage in layout.IndoorPassages)
		{
			WriteRibbonObj(sw, passage.Centerline, passage.WidthMeters, 0, -0.05, 0.06, "ceiling_mat", "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
			double half = passage.WidthMeters * 0.5;
			WriteRibbonObj(sw, passage.Centerline, 0.24, half, 0, 2.8, "wall_mat", "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
			WriteRibbonObj(sw, passage.Centerline, 0.24, -half, 0, 2.8, "wall_mat", "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
		}

		foreach (PlacedIndoorArea area in layout.IndoorAreas)
			WritePrismObj(sw, area.Footprint, area.LevelMeters - 0.1, area.LevelMeters + 0.06, "ceiling_mat", "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);

		foreach (PlacedPoint point in layout.Points)
			ExportPointPropObj(sw, point.Source, point.Position, point.GroundHeightMeters, unitsPerMeter, ref vertexCount, ref faceCount);

		foreach (PlacedRestriction restriction in layout.Restrictions)
			ExportSignPostObj(sw, restriction.Position, restriction.GroundHeightMeters, unitsPerMeter, ref vertexCount, ref faceCount);

		_ = topMark;
	}

	private static void ExportSignPostObj(StreamWriter sw, Vec3 position, double groundMeters, double unitsPerMeter, ref long vertexCount, ref int faceCount)
	{
		// Reference: sign pole 3.5 m, sign bottom edge 2.2 m above road, type II plate 0.7 m.
		WriteBoxObj(sw, position, groundMeters, 0.12, 0.12, 3.5, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
		WriteBoxObj(sw, position, groundMeters + 2.2, 0.7, 0.08, 0.7, "roof_mat", unitsPerMeter, ref vertexCount, ref faceCount);
	}

	private static void ExportPointPropObj(StreamWriter sw, OsmPointFeature point, Vec3 pos, double ground, double unitsPerMeter, ref long vertexCount, ref int faceCount)
	{
		pos = new Vec3(pos.X, 0, pos.Z);
		switch (point.Kind)
		{
			case OsmPointKind.TrafficSignals:
				// 5 m mast with the signal head centred at driver eye height (~4.2 m).
				WriteBoxObj(sw, pos, ground, 0.18, 0.18, 5.0, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				WriteBoxObj(sw, pos, ground + 3.65, 0.4, 0.3, 1.1, "roof_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.Crossing:
				for (int i = -2; i <= 2; i++)
					// Reference: zebra crossing width 4 m.
					WriteBoxObj(sw, new Vec3(pos.X + i * 0.9, 0, pos.Z), ground + 0.12, 0.5, 4.0, 0.04, "ceiling_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				if (point.CrossingIsland)
					WriteBoxObj(sw, pos, ground + 0.12, 2.4, 1.0, 0.18, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				if (point.Kerb is "raised" or "lowered" or "flush")
				{
					double curb = RealisticDimensions.CurbHeightFor(point.Kerb);
					if (curb > 0.05)
					{
						WriteBoxObj(sw, new Vec3(pos.X + 2.45, 0, pos.Z), ground + 0.12, 0.2, 4.0, curb, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
						WriteBoxObj(sw, new Vec3(pos.X - 2.45, 0, pos.Z), ground + 0.12, 0.2, 4.0, curb, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
					}
				}
				break;
			case OsmPointKind.GiveWay:
			case OsmPointKind.StopSign:
			case OsmPointKind.RestrictionSign:
				ExportSignPostObj(sw, pos, ground, unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.BusStop:
			case OsmPointKind.TramStop:
				WriteBoxObj(sw, pos, ground, 4.0, 1.4, 0.18, "ground_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				WriteBoxObj(sw, pos, ground + 2.5, 4.4, 1.8, 0.1, "roof_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				WriteBoxObj(sw, new Vec3(pos.X - 1.8, 0, pos.Z), ground, 0.12, 0.12, 2.5, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				WriteBoxObj(sw, new Vec3(pos.X + 1.8, 0, pos.Z), ground, 0.12, 0.12, 2.5, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.RailwayCrossing:
				WriteBoxObj(sw, pos, ground, 0.15, 0.15, 3.4, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				WriteBoxObj(sw, pos, ground + 2.9, 1.2, 0.08, 0.3, "roof_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				// Barrier arm at car-window height, reaching across the lane.
				WriteBoxObj(sw, pos, ground + 1.05, 3.2, 0.08, 0.3, "roof_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.RailwaySwitch:
				WriteBoxObj(sw, pos, ground, 0.6, 0.6, 0.8, "steel_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.Gate:
				WriteBoxObj(sw, pos, ground, 0.3, 0.3, 2.2, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.Pole:
				WriteBoxObj(sw, pos, ground, 0.25, 0.25, 8, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				WriteBoxObj(sw, pos, ground + 7.1, 1.8, 0.15, 0.15, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.Entrance:
				WriteBoxObj(sw, pos, ground + 0.02, 1.4, 0.4, 0.08, "ceiling_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.Bench:
			{
				double halfLength = RealisticDimensions.BenchLengthMeters * 0.5;
				double seatTop = RealisticDimensions.BenchSeatHeightMeters - RealisticDimensions.BenchSeatThicknessMeters;
				WriteBoxObj(sw, pos, ground + seatTop, RealisticDimensions.BenchLengthMeters, RealisticDimensions.BenchDepthMeters, RealisticDimensions.BenchSeatThicknessMeters, "roof_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				double backZ = (-RealisticDimensions.BenchDepthMeters + RealisticDimensions.BenchBackThicknessMeters) * 0.5;
				WriteBoxObj(sw, new Vec3(pos.X, 0, pos.Z + backZ), ground + RealisticDimensions.BenchSeatHeightMeters, RealisticDimensions.BenchLengthMeters, RealisticDimensions.BenchBackThicknessMeters, RealisticDimensions.BenchBackHeightMeters - RealisticDimensions.BenchSeatHeightMeters, "roof_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				foreach (double side in new[] { -halfLength + 0.1, halfLength - 0.1 })
					WriteBoxObj(sw, new Vec3(pos.X + side, 0, pos.Z), ground, 0.08, RealisticDimensions.BenchDepthMeters, seatTop, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			}
			case OsmPointKind.Cafe:
			{
				double tableTop = RealisticDimensions.CafeTableHeightMeters - RealisticDimensions.CafeTableTopThicknessMeters;
				double parasolBottom = RealisticDimensions.CafeParasolHeightMeters - RealisticDimensions.CafeParasolThicknessMeters;
				WriteBoxObj(sw, pos, ground + tableTop, RealisticDimensions.CafeTableSizeMeters, RealisticDimensions.CafeTableSizeMeters, RealisticDimensions.CafeTableTopThicknessMeters, "roof_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				WriteBoxObj(sw, pos, ground, RealisticDimensions.CafePoleSizeMeters, RealisticDimensions.CafePoleSizeMeters, parasolBottom, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				WriteBoxObj(sw, pos, ground + parasolBottom, RealisticDimensions.CafeParasolDiameterMeters, RealisticDimensions.CafeParasolDiameterMeters, RealisticDimensions.CafeParasolThicknessMeters, "roof_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			}
			case OsmPointKind.Memorial:
				WriteBoxObj(sw, pos, ground, RealisticDimensions.MemorialBaseLengthMeters, RealisticDimensions.MemorialBaseDepthMeters, RealisticDimensions.MemorialBaseHeightMeters, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				WriteBoxObj(sw, pos, ground + RealisticDimensions.MemorialBaseHeightMeters, RealisticDimensions.MemorialSteleWidthMeters, RealisticDimensions.MemorialSteleDepthMeters, RealisticDimensions.MemorialSteleHeightMeters, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.Artwork:
				WriteBoxObj(sw, pos, ground, RealisticDimensions.ArtworkPedestalSizeMeters, RealisticDimensions.ArtworkPedestalSizeMeters, RealisticDimensions.ArtworkPedestalHeightMeters, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				WriteBoxObj(sw, pos, ground + RealisticDimensions.ArtworkPedestalHeightMeters, RealisticDimensions.ArtworkSculptureSizeMeters, RealisticDimensions.ArtworkSculptureSizeMeters, RealisticDimensions.ArtworkSculptureHeightMeters, "roof_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.Toilets:
				WriteBoxObj(sw, pos, ground, RealisticDimensions.ToiletKioskSizeMeters, RealisticDimensions.ToiletKioskSizeMeters, RealisticDimensions.ToiletKioskHeightMeters, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				WriteBoxObj(sw, pos, ground + RealisticDimensions.ToiletKioskHeightMeters, RealisticDimensions.ToiletKioskRoofSizeMeters, RealisticDimensions.ToiletKioskRoofSizeMeters, RealisticDimensions.ToiletKioskRoofThicknessMeters, "roof_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.WasteBin:
				WriteBoxObj(sw, pos, ground, RealisticDimensions.WasteBinSizeMeters, RealisticDimensions.WasteBinSizeMeters, RealisticDimensions.WasteBinHeightMeters, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.ShopSign:
				WriteBoxObj(sw, pos, ground, 0.08, 0.08, RealisticDimensions.ShopSignPoleHeightMeters, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				WriteBoxObj(sw, pos, ground + RealisticDimensions.ShopSignPlateBottomMeters, RealisticDimensions.ShopSignPlateWidthMeters, RealisticDimensions.ShopSignPlateThicknessMeters, RealisticDimensions.ShopSignPlateHeightMeters, "roof_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.ParkSign:
			{
				double halfWidth = RealisticDimensions.ParkBoardWidthMeters * 0.5 - 0.1;
				foreach (double side in new[] { -halfWidth, halfWidth })
					WriteBoxObj(sw, new Vec3(pos.X + side, 0, pos.Z), ground, 0.08, 0.08, RealisticDimensions.ParkPostHeightMeters, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				WriteBoxObj(sw, pos, ground + RealisticDimensions.ParkBoardBottomMeters, RealisticDimensions.ParkBoardWidthMeters, RealisticDimensions.ParkBoardThicknessMeters, RealisticDimensions.ParkBoardHeightMeters, "roof_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			}
			case OsmPointKind.StopPosition:
				WriteBoxObj(sw, pos, ground, 0.08, 0.08, RealisticDimensions.StopPoleHeightMeters, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				WriteBoxObj(sw, pos, ground + RealisticDimensions.StopPoleHeightMeters - RealisticDimensions.StopFlagSizeMeters - 0.1, RealisticDimensions.StopFlagSizeMeters, 0.06, RealisticDimensions.StopFlagSizeMeters, "roof_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.Bollard:
				WriteBoxObj(sw, pos, ground, RealisticDimensions.BollardDiameterMeters, RealisticDimensions.BollardDiameterMeters, RealisticDimensions.BollardHeightMeters, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.Block:
				WriteBoxObj(sw, pos, ground, RealisticDimensions.BlockLengthMeters, RealisticDimensions.BlockDepthMeters, RealisticDimensions.BlockHeightMeters, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			case OsmPointKind.Kerb:
				WriteBoxObj(sw, pos, ground, RealisticDimensions.KerbLengthMeters, RealisticDimensions.KerbWidthMeters, RealisticDimensions.KerbHeightMeters, "wall_mat", unitsPerMeter, ref vertexCount, ref faceCount);
				break;
			default:
			{
				IReadOnlyList<PointPropPart> parts = PointPropBuilder.Build(point);
				if (parts.Count == 0)
				{
					WriteBoxObj(sw, pos, ground, 0.4, 0.4, 1.0, "roof_mat", unitsPerMeter, ref vertexCount, ref faceCount);
					break;
				}
				foreach (PointPropPart part in parts)
				{
					var center = new Vec3(pos.X + part.LocalX, 0, pos.Z + part.LocalZ);
					WriteBoxObj(sw, center, ground + part.BottomMeters, part.SizeXMeters, part.SizeZMeters, part.HeightMeters, PointMaterialForSlot(part.Slot), unitsPerMeter, ref vertexCount, ref faceCount);
				}
				break;
			}
		}
	}

	private static string PointMaterialForSlot(PointPropSlot slot) => slot switch
	{
		PointPropSlot.Roof => "roof_mat",
		PointPropSlot.Ground => "ground_mat",
		PointPropSlot.Ceiling => "ceiling_mat",
		PointPropSlot.RailSteel => "steel_mat",
		_ => "wall_mat",
	};

	/// <summary>Writes a convex footprint as an OBJ prism with top/bottom faces and walls.</summary>
	private static void WritePrismObj(
		StreamWriter sw,
		Polygon footprint,
		double bottomMeters,
		double topMeters,
		string topMaterial,
		string sideMaterial,
		double unitsPerMeter,
		ref long vertexCount,
		ref int faceCount)
	{
		Polygon normalized = footprint.EnsureCcw();
		IReadOnlyList<Polygon> parts = normalized.IsConvex() ? [normalized] : ConvexPartitioner.Partition(normalized);
		foreach (Polygon part in parts)
		{
			sw.Write($"usemtl {topMaterial}\ns off\n");
			long first = vertexCount + 1;
			for (int k = part.Count - 1; k >= 0; k--)
			{
				sw.Write($"v {ExportHelpers.ToObjCoordinates(part.At(k), topMeters, unitsPerMeter)}\n");
				vertexCount++;
			}
			WriteFace(sw, first, part.Count);
			faceCount++;

			long bottomFirst = vertexCount + 1;
			for (int k = 0; k < part.Count; k++)
			{
				sw.Write($"v {ExportHelpers.ToObjCoordinates(part.At(k), bottomMeters, unitsPerMeter)}\n");
				vertexCount++;
			}
			WriteFace(sw, bottomFirst, part.Count);
			faceCount++;

			sw.Write($"usemtl {sideMaterial}\ns off\n");
			for (int j = 0; j < part.Count; j++)
			{
				Vec3 a = part.At(j);
				Vec3 b = part.At(j + 1);
				long wallFirst = vertexCount + 1;
				sw.Write($"v {ExportHelpers.ToObjCoordinates(a, topMeters, unitsPerMeter)}\n");
				sw.Write($"v {ExportHelpers.ToObjCoordinates(b, topMeters, unitsPerMeter)}\n");
				sw.Write($"v {ExportHelpers.ToObjCoordinates(b, bottomMeters, unitsPerMeter)}\n");
				sw.Write($"v {ExportHelpers.ToObjCoordinates(a, bottomMeters, unitsPerMeter)}\n");
				vertexCount += 4;
				sw.Write($"f {wallFirst} {wallFirst + 1} {wallFirst + 2} {wallFirst + 3}\n");
				faceCount++;
			}
		}
	}

	private static void WriteRibbonObj(
		StreamWriter sw,
		Vec3[] centerline,
		double width,
		double lateralOffset,
		double bottomMeters,
		double topMeters,
		string topMaterial,
		string sideMaterial,
		double unitsPerMeter,
		ref long vertexCount,
		ref int faceCount,
		IReadOnlyList<double>? groundProfile = null)
	{
		if (centerline.Length < 2 || width <= 0)
			return;
		double halfWidth = width * 0.5;
		for (int i = 0; i < centerline.Length - 1; i++)
		{
			double ground = groundProfile is { Count: > 1 } && i + 1 < groundProfile.Count
				? (groundProfile[i] + groundProfile[i + 1]) * 0.5
				: 0;
			Polygon corners = RibbonCorners(centerline[i], centerline[i + 1], halfWidth, lateralOffset);
			WritePrismObj(sw, corners, bottomMeters + ground, topMeters + ground, topMaterial, sideMaterial, unitsPerMeter, ref vertexCount, ref faceCount);
		}
	}

	private static void WriteBoxObj(
		StreamWriter sw,
		Vec3 center,
		double bottomMeters,
		double sizeXMeters,
		double sizeZMeters,
		double heightMeters,
		string material,
		double unitsPerMeter,
		ref long vertexCount,
		ref int faceCount)
	{
		double hx = sizeXMeters * 0.5;
		double hz = sizeZMeters * 0.5;
		var corners = new Polygon(new[]
		{
			new Vec3(center.X - hx, 0, center.Z - hz),
			new Vec3(center.X + hx, 0, center.Z - hz),
			new Vec3(center.X + hx, 0, center.Z + hz),
			new Vec3(center.X - hx, 0, center.Z + hz)
		}).EnsureCcw();
		WritePrismObj(sw, corners, bottomMeters, bottomMeters + heightMeters, material, material, unitsPerMeter, ref vertexCount, ref faceCount);
	}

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

	/// <summary>Writes a tapered prism (frustum) between two matching rings, as one canopy tier.</summary>
	private static void WriteFrustumObj(
		StreamWriter sw,
		Polygon bottomPolygon,
		Polygon topPolygon,
		double bottomMeters,
		double topMeters,
		string material,
		double unitsPerMeter,
		ref long vertexCount,
		ref int faceCount)
	{
		int sides = bottomPolygon.Count;
		if (sides < 3 || topPolygon.Count != sides)
			return;

		sw.Write($"usemtl {material}\ns off\n");
		long topFirst = vertexCount + 1;
		for (int k = sides - 1; k >= 0; k--)
		{
			sw.Write($"v {ExportHelpers.ToObjCoordinates(topPolygon.At(k), topMeters, unitsPerMeter)}\n");
			vertexCount++;
		}
		WriteFace(sw, topFirst, sides);
		faceCount++;

		long bottomFirst = vertexCount + 1;
		for (int k = 0; k < sides; k++)
		{
			sw.Write($"v {ExportHelpers.ToObjCoordinates(bottomPolygon.At(k), bottomMeters, unitsPerMeter)}\n");
			vertexCount++;
		}
		WriteFace(sw, bottomFirst, sides);
		faceCount++;

		for (int j = 0; j < sides; j++)
		{
			Vec3 topA = topPolygon.At(j);
			Vec3 topB = topPolygon.At(j + 1);
			Vec3 bottomA = bottomPolygon.At(j);
			Vec3 bottomB = bottomPolygon.At(j + 1);
			long wallFirst = vertexCount + 1;
			sw.Write($"v {ExportHelpers.ToObjCoordinates(topA, topMeters, unitsPerMeter)}\n");
			sw.Write($"v {ExportHelpers.ToObjCoordinates(topB, topMeters, unitsPerMeter)}\n");
			sw.Write($"v {ExportHelpers.ToObjCoordinates(bottomB, bottomMeters, unitsPerMeter)}\n");
			sw.Write($"v {ExportHelpers.ToObjCoordinates(bottomA, bottomMeters, unitsPerMeter)}\n");
			vertexCount += 4;
			sw.Write($"f {wallFirst} {wallFirst + 1} {wallFirst + 2} {wallFirst + 3}\n");
			faceCount++;
		}
	}

	private static Polygon RegularPolygonObj(Vec3 center, double radius, int sides)
	{
		var vertices = new Vec3[sides];
		for (int i = 0; i < sides; i++)
		{
			double angle = 2.0 * Math.PI * i / sides;
			vertices[i] = new Vec3(center.X + Math.Cos(angle) * radius, 0, center.Z + Math.Sin(angle) * radius);
		}
		return new Polygon(vertices).EnsureCcw();
	}

	private static void WriteFace(StreamWriter sw, long first, int count)
	{
		sw.Write("f");
		for (int i = 0; i < count; i++)
			sw.Write($" {first + i}");
		sw.Write("\n");
	}
}
