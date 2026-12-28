namespace Osm2ValveMaps.Core;

/// <summary>A building footprint and its convex pieces in local map metres.</summary>
public sealed class PlacedBuilding
{
	public PlacedBuilding(OsmBuilding source, Polygon footprint, IReadOnlyList<Polygon> parts)
	{
		Source = source;
		Footprint = footprint;
		Parts = parts;
	}

	public OsmBuilding Source { get; }
	public Polygon Footprint { get; }
	public IReadOnlyList<Polygon> Parts { get; }
	public double Height => Source.Height;
	public double MinHeight => Source.MinHeight;

	/// <summary>
	/// Ground level under the footprint in metres, sampled from OSM <c>ele</c> data. Zero when
	/// the extract has no height samples, which keeps every building on the flat ground plane.
	/// </summary>
	public double GroundHeightMeters { get; init; }
}

/// <summary>A road centreline projected to local map metres with width and vertical offset.</summary>
public sealed class PlacedRoad
{
	public PlacedRoad(OsmRoad source, Vec3[] centerline, double width, double verticalOffsetMeters = 0, bool isTunnel = false)
	{
		Source = source;
		Centerline = centerline;
		Width = width;
		VerticalOffsetMeters = verticalOffsetMeters;
		IsTunnel = isTunnel;
	}

	public OsmRoad Source { get; }
	public Vec3[] Centerline { get; }
	public double Width { get; }
	public double VerticalOffsetMeters { get; }
	public bool IsTunnel { get; }

	/// <summary>
	/// Sampled ground height in metres under the carriageway, one value per centreline point.
	/// Empty when the extract carried no <c>ele</c> data, in which case roads stay on the
	/// flat zero plane and <see cref="VerticalOffsetMeters"/> alone decides the surface.
	/// </summary>
	public IReadOnlyList<double> GroundProfileMeters { get; init; } = Array.Empty<double>();
}

/// <summary>Vegetation feature projected to local map metres (point or polygon).</summary>
public sealed class PlacedVegetation
{
	public PlacedVegetation(OsmVegetation source, Vec3 position, Polygon? footprint, VegetationType type)
	{
		Source = source;
		Position = position;
		Footprint = footprint;
		Type = type;
	}

	public OsmVegetation Source { get; }
	public Vec3 Position { get; }
	public Polygon? Footprint { get; } // null for point features (trees)
	public VegetationType Type { get; }

	/// <summary>Ground level under the feature in metres, from OSM <c>ele</c> samples.</summary>
	public double GroundHeightMeters { get; init; }
}

/// <summary>Water body projected to local metres: a polygon footprint or a linear centreline.</summary>
public sealed class PlacedWaterBody
{
	public PlacedWaterBody(OsmWaterBody source, Polygon? footprint, Vec3[]? centerline, double width)
	{
		Source = source;
		Footprint = footprint;
		Centerline = centerline;
		Width = width;
	}

	public OsmWaterBody Source { get; }
	public Polygon? Footprint { get; }
	public Vec3[]? Centerline { get; }
	public double Width { get; }

	/// <summary>
	/// Isolated courtyard-style holes cut out of <see cref="Footprint"/>. They stay separate so
	/// every exporter can cut them where its own terrain/shore rules need it.
	/// </summary>
	public IReadOnlyList<Polygon> Holes { get; init; } = Array.Empty<Polygon>();

	/// <summary>Ground level under this water surface in metres, from OSM <c>ele</c> samples.</summary>
	public double GroundHeightMeters { get; init; }

	/// <summary>Water surface height in metres: the lowest sampled point plus the 0.05 m waterline.</summary>
	public double SurfaceHeightMeters => GroundHeightMeters + 0.05;

	/// <summary>Ground height under each centreline point for linear water, from OSM <c>ele</c> samples.</summary>
	public IReadOnlyList<double> GroundProfileMeters { get; init; } = Array.Empty<double>();
}

/// <summary>Landuse polygon projected to local metres.</summary>
public sealed class PlacedLanduse
{
	public PlacedLanduse(OsmLandusePolygon source, Polygon footprint, Vec3 centroid)
	{
		Source = source;
		Footprint = footprint;
		Centroid = centroid;
	}

	public OsmLandusePolygon Source { get; }
	public Polygon Footprint { get; }
	public Vec3 Centroid { get; }

	/// <summary>Ground level under the patch centroid in metres, from OSM <c>ele</c> samples.</summary>
	public double GroundHeightMeters { get; init; }
}

/// <summary>Railway/tram centreline projected to local metres with resolved gauge.</summary>
public sealed class PlacedRailway
{
	public PlacedRailway(OsmRailway source, Vec3[] centerline, double gaugeMeters)
	{
		Source = source;
		Centerline = centerline;
		GaugeMeters = gaugeMeters;
	}

	public OsmRailway Source { get; }
	public Vec3[] Centerline { get; }
	public double GaugeMeters { get; }

	/// <summary>Ground height under each sleeper position in metres, from OSM <c>ele</c> samples.</summary>
	public IReadOnlyList<double> GroundProfileMeters { get; init; } = Array.Empty<double>();
}

/// <summary>Linear barrier projected to local metres with resolved height.</summary>
public sealed class PlacedBarrier
{
	public PlacedBarrier(OsmBarrier source, Vec3[] centerline, double heightMeters)
	{
		Source = source;
		Centerline = centerline;
		HeightMeters = heightMeters;
	}

	public OsmBarrier Source { get; }
	public Vec3[] Centerline { get; }
	public double HeightMeters { get; }

	/// <summary>Ground height under each barrier point in metres, from OSM <c>ele</c> samples.</summary>
	public IReadOnlyList<double> GroundProfileMeters { get; init; } = Array.Empty<double>();
}

/// <summary>Point feature projected to local metres.</summary>
public sealed class PlacedPoint
{
	public PlacedPoint(OsmPointFeature source, Vec3 position)
	{
		Source = source;
		Position = position;
	}

	public OsmPointFeature Source { get; }
	public Vec3 Position { get; }

	/// <summary>Ground level under the point in metres, from OSM <c>ele</c> samples.</summary>
	public double GroundHeightMeters { get; init; }
}

/// <summary>Power line centreline projected to local metres.</summary>
public sealed class PlacedPowerLine
{
	public PlacedPowerLine(OsmPowerLine source, Vec3[] centerline, double heightMeters)
	{
		Source = source;
		Centerline = centerline;
		HeightMeters = heightMeters;
	}

	public OsmPowerLine Source { get; }
	public Vec3[] Centerline { get; }
	public double HeightMeters { get; }

	/// <summary>Ground height under each pylon/span point in metres, from OSM <c>ele</c> samples.</summary>
	public IReadOnlyList<double> GroundProfileMeters { get; init; } = Array.Empty<double>();
}

/// <summary>Boundary centreline projected to local metres.</summary>
public sealed class PlacedBoundary
{
	public PlacedBoundary(OsmBoundary source, Vec3[] centerline)
	{
		Source = source;
		Centerline = centerline;
	}

	public OsmBoundary Source { get; }
	public Vec3[] Centerline { get; }
}

/// <summary>Route relation resolved to the projected centrelines of its member ways.</summary>
public sealed class PlacedRoute
{
	public PlacedRoute(OsmRoute source, IReadOnlyList<Vec3[]> segments)
	{
		Source = source;
		Segments = segments;
	}

	public OsmRoute Source { get; }
	public IReadOnlyList<Vec3[]> Segments { get; }
}

/// <summary>Turn restriction marker at the via node.</summary>
public sealed class PlacedRestriction
{
	public PlacedRestriction(OsmRestriction source, Vec3 position)
	{
		Source = source;
		Position = position;
	}

	public OsmRestriction Source { get; }
	public Vec3 Position { get; }

	/// <summary>Ground level under the restriction sign in metres, from OSM <c>ele</c> samples.</summary>
	public double GroundHeightMeters { get; init; }
}

/// <summary>Indoor passage centreline projected to local metres.</summary>
public sealed class PlacedIndoorPassage
{
	public PlacedIndoorPassage(OsmIndoorPassage source, Vec3[] centerline, double widthMeters)
	{
		Source = source;
		Centerline = centerline;
		WidthMeters = widthMeters;
	}

	public OsmIndoorPassage Source { get; }
	public Vec3[] Centerline { get; }
	public double WidthMeters { get; }
}

/// <summary>Indoor area polygon projected to local metres at its level height.</summary>
public sealed class PlacedIndoorArea
{
	public PlacedIndoorArea(OsmIndoorArea source, Polygon footprint, double levelMeters)
	{
		Source = source;
		Footprint = footprint;
		LevelMeters = levelMeters;
	}

	public OsmIndoorArea Source { get; }
	public Polygon Footprint { get; }
	public double LevelMeters { get; }
}

/// <summary>All valid geometry projected and decomposed, ready for an exporter.</summary>
public sealed class MapLayout
{
	private const double DuplicateVertexTolerance = 1e-7;

	public MapLayout(
		IReadOnlyList<PlacedBuilding> buildings,
		IReadOnlyList<PlacedRoad> roads,
		IReadOnlyList<PlacedVegetation> vegetation,
		IReadOnlyList<string> warnings,
		int skippedBuildings,
		int skippedRoads,
		int skippedVegetation,
		IReadOnlyList<PlacedWaterBody>? waterBodies = null,
		IReadOnlyList<PlacedLanduse>? landuse = null,
		IReadOnlyList<PlacedRailway>? railways = null,
		IReadOnlyList<PlacedBarrier>? barriers = null,
		IReadOnlyList<PlacedPoint>? points = null,
		IReadOnlyList<PlacedPowerLine>? powerLines = null,
		IReadOnlyList<PlacedBoundary>? boundaries = null,
		IReadOnlyList<PlacedRoute>? routes = null,
		IReadOnlyList<PlacedRestriction>? restrictions = null,
		IReadOnlyList<PlacedIndoorPassage>? indoorPassages = null,
		IReadOnlyList<PlacedIndoorArea>? indoorAreas = null,
		int skippedLayerFeatures = 0)
	{
		Buildings = buildings;
		Roads = roads;
		Vegetation = vegetation;
		Warnings = warnings;
		SkippedBuildings = skippedBuildings;
		SkippedRoads = skippedRoads;
		SkippedVegetation = skippedVegetation;
		WaterBodies = waterBodies ?? Array.Empty<PlacedWaterBody>();
		Landuse = landuse ?? Array.Empty<PlacedLanduse>();
		Railways = railways ?? Array.Empty<PlacedRailway>();
		Barriers = barriers ?? Array.Empty<PlacedBarrier>();
		Points = points ?? Array.Empty<PlacedPoint>();
		PowerLines = powerLines ?? Array.Empty<PlacedPowerLine>();
		Boundaries = boundaries ?? Array.Empty<PlacedBoundary>();
		Routes = routes ?? Array.Empty<PlacedRoute>();
		Restrictions = restrictions ?? Array.Empty<PlacedRestriction>();
		IndoorPassages = indoorPassages ?? Array.Empty<PlacedIndoorPassage>();
		IndoorAreas = indoorAreas ?? Array.Empty<PlacedIndoorArea>();
		SkippedLayerFeatures = skippedLayerFeatures;

		bool first = true;
		foreach (PlacedBuilding building in buildings)
		{
			foreach (Vec3 vertex in building.Footprint.Vertices)
			{
				if (first)
				{
					MinX = MaxX = vertex.X;
					MinZ = MaxZ = vertex.Z;
					first = false;
				}
				else
				{
					MinX = Math.Min(MinX, vertex.X);
					MaxX = Math.Max(MaxX, vertex.X);
					MinZ = Math.Min(MinZ, vertex.Z);
					MaxZ = Math.Max(MaxZ, vertex.Z);
				}
			}
			MaxHeight = Math.Max(MaxHeight, building.Height);
		}

		foreach (PlacedRoad road in roads)
		{
			foreach (Vec3 vertex in road.Centerline)
			{
				if (first)
				{
					MinX = MaxX = vertex.X;
					MinZ = MaxZ = vertex.Z;
					first = false;
				}
				else
				{
					MinX = Math.Min(MinX, vertex.X);
					MaxX = Math.Max(MaxX, vertex.X);
					MinZ = Math.Min(MinZ, vertex.Z);
					MaxZ = Math.Max(MaxZ, vertex.Z);
				}
			}
		}

		foreach (PlacedVegetation veg in vegetation)
		{
			if (first)
			{
				MinX = MaxX = veg.Position.X;
				MinZ = MaxZ = veg.Position.Z;
				first = false;
			}
			else
			{
				MinX = Math.Min(MinX, veg.Position.X);
				MaxX = Math.Max(MaxX, veg.Position.X);
				MinZ = Math.Min(MinZ, veg.Position.Z);
				MaxZ = Math.Max(MaxZ, veg.Position.Z);
			}
		}

		void Include(Vec3 vertex)
		{
			if (first)
			{
				MinX = MaxX = vertex.X;
				MinZ = MaxZ = vertex.Z;
				first = false;
			}
			else
			{
				MinX = Math.Min(MinX, vertex.X);
				MaxX = Math.Max(MaxX, vertex.X);
				MinZ = Math.Min(MinZ, vertex.Z);
				MaxZ = Math.Max(MaxZ, vertex.Z);
			}
		}

		foreach (PlacedWaterBody water in WaterBodies)
		{
			if (water.Footprint is not null)
				foreach (Vec3 vertex in water.Footprint.Vertices) Include(vertex);
			if (water.Centerline is not null)
				foreach (Vec3 vertex in water.Centerline) Include(vertex);
		}
		foreach (PlacedLanduse area in Landuse)
			foreach (Vec3 vertex in area.Footprint.Vertices) Include(vertex);
		foreach (PlacedRailway railway in Railways)
			foreach (Vec3 vertex in railway.Centerline) Include(vertex);
		foreach (PlacedBarrier barrier in Barriers)
			foreach (Vec3 vertex in barrier.Centerline) Include(vertex);
		foreach (PlacedPoint point in Points)
			Include(point.Position);
		foreach (PlacedPowerLine line in PowerLines)
			foreach (Vec3 vertex in line.Centerline) Include(vertex);
		foreach (PlacedBoundary boundary in Boundaries)
			foreach (Vec3 vertex in boundary.Centerline) Include(vertex);
		foreach (PlacedRoute route in Routes)
			foreach (Vec3[] segment in route.Segments)
				foreach (Vec3 vertex in segment) Include(vertex);
		foreach (PlacedRestriction restriction in Restrictions)
			Include(restriction.Position);
		foreach (PlacedIndoorPassage passage in IndoorPassages)
			foreach (Vec3 vertex in passage.Centerline) Include(vertex);
		foreach (PlacedIndoorArea area in IndoorAreas)
			foreach (Vec3 vertex in area.Footprint.Vertices) Include(vertex);
	}

	public IReadOnlyList<PlacedBuilding> Buildings { get; }
	public IReadOnlyList<PlacedRoad> Roads { get; }
	public IReadOnlyList<PlacedVegetation> Vegetation { get; private set; }
	public IReadOnlyList<string> Warnings { get; }
	public int SkippedBuildings { get; }
	public int SkippedRoads { get; }
	public int SkippedVegetation { get; }
	public IReadOnlyList<PlacedWaterBody> WaterBodies { get; }
	public IReadOnlyList<PlacedLanduse> Landuse { get; }
	public IReadOnlyList<PlacedRailway> Railways { get; }
	public IReadOnlyList<PlacedBarrier> Barriers { get; }
	public IReadOnlyList<PlacedPoint> Points { get; }
	public IReadOnlyList<PlacedPowerLine> PowerLines { get; }
	public IReadOnlyList<PlacedBoundary> Boundaries { get; }
	public IReadOnlyList<PlacedRoute> Routes { get; }
	public IReadOnlyList<PlacedRestriction> Restrictions { get; }
	public IReadOnlyList<PlacedIndoorPassage> IndoorPassages { get; }
	public IReadOnlyList<PlacedIndoorArea> IndoorAreas { get; }
	public int SkippedLayerFeatures { get; }

	/// <summary>Ground surface sampled from OSM <c>ele</c> tags; flat when the extract has none.</summary>
	public TerrainElevation Terrain { get; private set; } = TerrainElevation.Flat;

	/// <summary>True when any feature or the ground itself carries a non-zero height.</summary>
	public bool HasRelief => !Terrain.IsFlat;
	public double MinX { get; private set; }
	public double MaxX { get; private set; }
	public double MinZ { get; private set; }
	public double MaxZ { get; private set; }
	public double MaxHeight { get; }
	public bool IsEmpty =>
		Buildings.Count == 0 && Roads.Count == 0 && Vegetation.Count == 0
		&& WaterBodies.Count == 0 && Landuse.Count == 0 && Railways.Count == 0
		&& Barriers.Count == 0 && Points.Count == 0 && PowerLines.Count == 0
		&& Boundaries.Count == 0 && Routes.Count == 0 && Restrictions.Count == 0
		&& IndoorPassages.Count == 0 && IndoorAreas.Count == 0;

	public static MapLayout Build(
		OsmMap map,
		MapProjection projection,
		GeoBounds? regionBounds = null,
		bool importRoads = true,
		bool importVegetation = true,
		OsmLayerSet? layers = null)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentNullException.ThrowIfNull(projection);
		OsmLayerSet enabledLayers = layers ?? OsmLayerSet.All;
		bool roadsEnabled = importRoads && enabledLayers.Contains(OsmLayer.Roads);
		bool treesEnabled = importVegetation && enabledLayers.Contains(OsmLayer.Trees);
		bool vegetationEnabled = importVegetation && enabledLayers.Contains(OsmLayer.Vegetation);
		bool grassEnabled = enabledLayers.Contains(OsmLayer.Grass);

		var placedBuildings = new List<PlacedBuilding>();
		var placedRoads = new List<PlacedRoad>();
		var placedVegetation = new List<PlacedVegetation>();
		var placedWaterBodies = new List<PlacedWaterBody>();
		var placedLanduse = new List<PlacedLanduse>();
		var placedRailways = new List<PlacedRailway>();
		var placedBarriers = new List<PlacedBarrier>();
		var placedPoints = new List<PlacedPoint>();
		var placedPowerLines = new List<PlacedPowerLine>();
		var placedBoundaries = new List<PlacedBoundary>();
		var placedRoutes = new List<PlacedRoute>();
		var placedRestrictions = new List<PlacedRestriction>();
		var placedIndoorPassages = new List<PlacedIndoorPassage>();
		var placedIndoorAreas = new List<PlacedIndoorArea>();
		var warnings = new List<string>();
		int skippedBuildings = 0;
		int skippedRoads = 0;
		int skippedVegetation = 0;
		int skippedLayerFeatures = 0;

		// Terrain comes first: every footprint below is anchored to this surface, so the
		// sampled heights are consistent between buildings, roads and water.
		TerrainElevation terrain = TerrainElevation.FromNodes(map.Nodes.Values, projection);

		double[] SampleGroundProfile(Vec3[] line)
		{
			if (terrain.IsFlat)
				return Array.Empty<double>();
			var heights = new double[line.Length];
			for (int i = 0; i < line.Length; i++)
				heights[i] = terrain.HeightAt(line[i].X, line[i].Z);
			return heights;
		}

		foreach (OsmBuilding building in map.Buildings)
		{
			if (regionBounds is GeoBounds region)
			{
				(double lat, double lon) = RegionGeometry.GetCentroid(map, building);
				if (!region.Contains(lat, lon))
					continue;
			}

			var projected = new List<Vec3>(building.NodeIds.Length);
			foreach (long nodeId in building.NodeIds)
			{
				Vec3 point = projection.Project(map.Nodes[nodeId]);
				if (projected.Count == 0 || Vec3.DistanceXZ(projected[^1], point) > DuplicateVertexTolerance)
					projected.Add(point);
			}

			if (projected.Count > 1 && Vec3.DistanceXZ(projected[0], projected[^1]) <= DuplicateVertexTolerance)
				projected.RemoveAt(projected.Count - 1);

			if (projected.Count < 3)
			{
				warnings.Add($"Skipped building way {building.Id}: footprint collapses to fewer than three distinct points.");
				skippedBuildings++;
				continue;
			}

			Polygon footprint = new Polygon(projected.ToArray()).EnsureCcw();
			Polygon? simplified = footprint.SimplifyCollinear(ConvexPartitioner.DefaultCollinearTolerance);
			if (simplified is null)
			{
				warnings.Add($"Skipped building way {building.Id}: footprint is degenerate.");
				skippedBuildings++;
				continue;
			}

			footprint = simplified.EnsureCcw();
			if (footprint.SignedArea() <= ConvexPartitioner.DefaultCollinearTolerance)
			{
				warnings.Add($"Skipped building way {building.Id}: footprint has no area.");
				skippedBuildings++;
				continue;
			}

			List<Polygon> parts = ConvexPartitioner.Partition(footprint);
			if (parts.Count == 0)
			{
				warnings.Add($"Skipped building way {building.Id}: could not decompose footprint into convex pieces.");
				skippedBuildings++;
				continue;
			}

			// Courtyards: cut every inner ring out of the footprint and partition again, so the
			// block is not a solid box around a hole that should be open to the sky.
			if (building.InnerNodeIds.Count > 0)
			{
				var holes = new List<Polygon>(building.InnerNodeIds.Count);
				foreach (long[] innerRing in building.InnerNodeIds)
				{
					var holePoints = new List<Vec3>(innerRing.Length);
					foreach (long nodeId in innerRing)
					{
						if (!map.Nodes.TryGetValue(nodeId, out OsmNode? holeNode))
							continue;
						Vec3 point = projection.Project(holeNode);
						if (holePoints.Count == 0 || Vec3.DistanceXZ(holePoints[^1], point) > DuplicateVertexTolerance)
							holePoints.Add(point);
					}

					if (holePoints.Count > 1 && Vec3.DistanceXZ(holePoints[0], holePoints[^1]) <= DuplicateVertexTolerance)
						holePoints.RemoveAt(holePoints.Count - 1);

					Polygon? hole = holePoints.Count >= 3 ? new Polygon(holePoints.ToArray()).SimplifyCollinear(ConvexPartitioner.DefaultCollinearTolerance) : null;
					if (hole is null || Math.Abs(hole.SignedArea()) <= ConvexPartitioner.DefaultCollinearTolerance)
						continue;
					holes.Add(hole.EnsureCcw());
				}

				if (holes.Count > 0 && PolygonHoles.Cut(footprint, holes) is Polygon cut)
				{
					List<Polygon> cutParts = ConvexPartitioner.Partition(cut);
					if (cutParts.Count > 0)
						parts = cutParts;
					else
						warnings.Add($"Building way {building.Id}: courtyard cut did not partition; kept the solid footprint.");
				}
			}

			placedBuildings.Add(new PlacedBuilding(building, footprint, parts)
			{
				GroundHeightMeters = terrain.HeightAt(footprint.Centroid().X, footprint.Centroid().Z)
			});
		}

		// Process roads
		IEnumerable<OsmRoad> roadsToProcess = roadsEnabled ? map.Roads : Array.Empty<OsmRoad>();
		foreach (OsmRoad road in roadsToProcess)
		{
			bool isTunnel = road.IsTunnel;
			Vec3[]? clipped = ProjectLineClipped(road.NodeIds, "road", road.Id);
			if (clipped is null)
			{
				if (regionBounds is null)
					skippedRoads++;
				continue;
			}

			double width = GetRoadWidth(road);
			double verticalOffset = road.Layer.HasValue
				? road.Layer.Value * RealisticDimensions.RoadVerticalOffsetPerLayerMeters
				: road.IsTunnel
					? RealisticDimensions.TunnelRoadSurfaceDepthMeters - RealisticDimensions.RoadSurfaceHeightMeters
					: road.IsBridge ? RealisticDimensions.RoadVerticalOffsetPerLayerMeters : 0.0;
			if (road.IsEmbankment.HasValue)
			{
				double relief = road.FeatureHeight is > 0 and double explicitHeight
					? explicitHeight
					: RealisticDimensions.DefaultEmbankmentHeightMeters;
				verticalOffset += road.IsEmbankment.Value ? relief : -relief;
			}
			placedRoads.Add(new PlacedRoad(road, clipped, width, verticalOffset, isTunnel)
			{
				GroundProfileMeters = SampleGroundProfile(clipped)
			});
		}

		// Process vegetation
		IEnumerable<OsmVegetation> vegetationToProcess = (treesEnabled || vegetationEnabled) ? map.Vegetation : Array.Empty<OsmVegetation>();
		foreach (OsmVegetation veg in vegetationToProcess)
		{
			if (veg.NodeIds.Length == 1)
			{
				if (!treesEnabled)
					continue;
				// Point feature (tree)
				long nodeId = veg.NodeIds[0];
				if (!map.Nodes.TryGetValue(nodeId, out OsmNode? node))
				{
					warnings.Add($"Skipped vegetation {veg.Id}: referenced node {nodeId} is missing.");
					skippedVegetation++;
					continue;
				}

				if (regionBounds is GeoBounds region && !region.Contains(node.Lat, node.Lon))
					continue;

				Vec3 position = projection.Project(node);
				placedVegetation.Add(new PlacedVegetation(veg, position, null, veg.Type)
				{
					GroundHeightMeters = terrain.HeightAt(position.X, position.Z)
				});
			}
			else if (veg.NodeIds.Length >= 3)
			{
				if (!vegetationEnabled)
					continue;
				if (veg.Type is VegetationType.Grass or VegetationType.Meadow && !grassEnabled)
					continue;
				// Polygon feature (forest, grass, etc.)
				if (regionBounds is GeoBounds region)
				{
					// Use centroid for region check
					(double lat, double lon) = RegionGeometry.GetPolygonCentroid(map, veg.NodeIds);
					if (!region.Contains(lat, lon))
						continue;
				}

				var projected = new List<Vec3>(veg.NodeIds.Length);
				foreach (long nodeId in veg.NodeIds)
				{
					if (!map.Nodes.TryGetValue(nodeId, out OsmNode? node))
					{
						warnings.Add($"Skipped vegetation {veg.Id}: referenced node {nodeId} is missing.");
						skippedVegetation++;
						projected.Clear();
						break;
					}
					Vec3 point = projection.Project(node);
					if (projected.Count == 0 || Vec3.DistanceXZ(projected[^1], point) > DuplicateVertexTolerance)
						projected.Add(point);
				}

				if (projected.Count > 1 && Vec3.DistanceXZ(projected[0], projected[^1]) <= DuplicateVertexTolerance)
					projected.RemoveAt(projected.Count - 1);

				if (projected.Count < 3)
				{
					warnings.Add($"Skipped vegetation {veg.Id}: polygon collapses to fewer than three distinct points.");
					skippedVegetation++;
					continue;
				}

				Polygon footprint = new Polygon(projected.ToArray()).EnsureCcw();
				Vec3 centroid = footprint.Centroid();
				placedVegetation.Add(new PlacedVegetation(veg, centroid, footprint, veg.Type)
				{
					GroundHeightMeters = terrain.HeightAt(centroid.X, centroid.Z)
				});

				// A flat ground patch alone is barely visible, so wooded areas also get
				// individual trees scattered deterministically across their footprint.
				if (treesEnabled && veg.Type is VegetationType.Forest or VegetationType.Wood)
					AddScatteredTrees(placedVegetation, veg, footprint, projection, regionBounds);
			}
		}

		void WarnSkipped(string feature, long id, string reason)
		{
			warnings.Add($"Skipped {feature} {id}: {reason}");
			skippedLayerFeatures++;
		}

		bool PolygonInRegion(IReadOnlyList<long> nodeIds)
		{
			if (regionBounds is not GeoBounds region)
				return true;
			(double lat, double lon) = RegionGeometry.GetPolygonCentroid(map, [.. nodeIds]);
			return region.Contains(lat, lon);
		}

		/// <summary>
		/// Projects a linear feature clipped to the tile rectangle. Long ways (park paths,
		/// avenues, waterways) otherwise stay whole in the tile that owns their midpoint,
		/// reach hundreds of metres into neighbouring tiles and stretch the tile bounds.
		/// </summary>
		Vec3[]? ProjectLineClipped(IReadOnlyList<long> nodeIds, string feature, long id)
		{
			if (regionBounds is not GeoBounds clippedRegion)
				return ProjectLine(nodeIds, feature, id);

			var points = new List<(double Lat, double Lon)>(nodeIds.Count);
			foreach (long nodeId in nodeIds)
			{
				if (!map.Nodes.TryGetValue(nodeId, out OsmNode? node))
				{
					WarnSkipped(feature, id, $"referenced node {nodeId} is missing");
					return null;
				}
				points.Add((node.Lat, node.Lon));
			}

			var best = new List<(double Lat, double Lon)>();
			var chain = new List<(double Lat, double Lon)>();
			for (int i = 0; i + 1 < points.Count; i++)
			{
				if (!ClipSegment(points[i], points[i + 1], clippedRegion, out (double Lat, double Lon) a, out (double Lat, double Lon) b))
				{
					Consider(chain);
					chain = new List<(double Lat, double Lon)>();
					continue;
				}

				if (chain.Count == 0 || Math.Abs(chain[^1].Lat - a.Lat) > 1e-8 || Math.Abs(chain[^1].Lon - a.Lon) > 1e-8)
				{
					Consider(chain);
					chain = new List<(double Lat, double Lon)> { a, b };
				}
				else
					chain.Add(b);
			}
			Consider(chain);

			if (best.Count < 2)
				return null;

			var projected = new List<Vec3>(best.Count);
			foreach ((double lat, double lon) in best)
			{
				Vec3 point = projection.Project(lon, lat);
				if (projected.Count == 0 || Vec3.DistanceXZ(projected[^1], point) > DuplicateVertexTolerance)
					projected.Add(point);
			}
			return projected.Count >= 2 ? projected.ToArray() : null;

			void Consider(List<(double Lat, double Lon)> candidate)
			{
				if (candidate.Count < 2 || candidate.Count < best.Count)
					return;
				double length = 0;
				for (int i = 0; i + 1 < candidate.Count; i++)
					length += GeoDistance(candidate[i], candidate[i + 1]);
				if (best.Count < 2 || length >= GeoDistanceSum(best))
					best = new List<(double Lat, double Lon)>(candidate);
			}
		}

		static double GeoDistance((double Lat, double Lon) a, (double Lat, double Lon) b)
		{
			double dLat = a.Lat - b.Lat;
			double dLon = (a.Lon - b.Lon) * Math.Cos((a.Lat + b.Lat) * 0.5 * Math.PI / 180.0);
			return Math.Sqrt(dLat * dLat + dLon * dLon);
		}

		static double GeoDistanceSum(List<(double Lat, double Lon)> points)
		{
			double sum = 0;
			for (int i = 0; i + 1 < points.Count; i++)
				sum += GeoDistance(points[i], points[i + 1]);
			return sum;
		}

		// Liang-Barsky segment clip in geographic degrees.
		static bool ClipSegment(
			(double Lat, double Lon) p0,
			(double Lat, double Lon) p1,
			GeoBounds box,
			out (double Lat, double Lon) a,
			out (double Lat, double Lon) b)
		{
			double t0 = 0, t1 = 1;
			double dLon = p1.Lon - p0.Lon;
			double dLat = p1.Lat - p0.Lat;
			bool Clip(double p, double q)
			{
				if (Math.Abs(p) < 1e-18)
					return q >= 0;
				double r = q / p;
				if (p < 0)
				{
					if (r > t1) return false;
					if (r > t0) t0 = r;
				}
				else
				{
					if (r < t0) return false;
					if (r < t1) t1 = r;
				}
				return true;
			}
			if (!Clip(-dLon, p0.Lon - box.MinLon)
				|| !Clip(dLon, box.MaxLon - p0.Lon)
				|| !Clip(-dLat, p0.Lat - box.MinLat)
				|| !Clip(dLat, box.MaxLat - p0.Lat)
				|| t0 > t1)
			{
				a = default;
				b = default;
				return false;
			}
			a = (p0.Lat + t0 * dLat, p0.Lon + t0 * dLon);
			b = (p0.Lat + t1 * dLat, p0.Lon + t1 * dLon);
			return true;
		}

		Vec3[]? ProjectLine(IReadOnlyList<long> nodeIds, string feature, long id)
		{
			var projected = new List<Vec3>(nodeIds.Count);
			foreach (long nodeId in nodeIds)
			{
				if (!map.Nodes.TryGetValue(nodeId, out OsmNode? node))
				{
					WarnSkipped(feature, id, $"referenced node {nodeId} is missing");
					return null;
				}
				Vec3 point = projection.Project(node);
				if (projected.Count == 0 || Vec3.DistanceXZ(projected[^1], point) > DuplicateVertexTolerance)
					projected.Add(point);
			}
			if (projected.Count < 2)
			{
				WarnSkipped(feature, id, "centreline collapses to fewer than two distinct points");
				return null;
			}
			return projected.ToArray();
		}

		Polygon? ProjectPolygon(IReadOnlyList<long> nodeIds, string feature, long id)
		{
			var projected = new List<Vec3>(nodeIds.Count);
			foreach (long nodeId in nodeIds)
			{
				if (!map.Nodes.TryGetValue(nodeId, out OsmNode? node))
				{
					WarnSkipped(feature, id, $"referenced node {nodeId} is missing");
					return null;
				}
				Vec3 point = projection.Project(node);
				if (projected.Count == 0 || Vec3.DistanceXZ(projected[^1], point) > DuplicateVertexTolerance)
					projected.Add(point);
			}
			if (projected.Count > 1 && Vec3.DistanceXZ(projected[0], projected[^1]) <= DuplicateVertexTolerance)
				projected.RemoveAt(projected.Count - 1);
			if (projected.Count < 3)
			{
				WarnSkipped(feature, id, "polygon collapses to fewer than three distinct points");
				return null;
			}
			Polygon polygon = new Polygon(projected.ToArray()).EnsureCcw();
			if (polygon.SignedArea() <= ConvexPartitioner.DefaultCollinearTolerance)
			{
				WarnSkipped(feature, id, "polygon has no area");
				return null;
			}
			return polygon;
		}

		// Water bodies
		if (enabledLayers.Contains(OsmLayer.WaterBodies))
		{
			foreach (OsmWaterBody water in map.WaterBodies)
			{
				if (water.IsLinear)
				{
					Vec3[]? line = ProjectLineClipped(water.NodeIds, "waterway", water.Id);
					if (line is not null)
						placedWaterBodies.Add(new PlacedWaterBody(water, null, line, Math.Clamp(water.WidthMeters, 0.5, 60))
						{
							GroundProfileMeters = SampleGroundProfile(line)
						});
				}
				else
				{
					if (!PolygonInRegion(water.NodeIds))
						continue;
					Polygon? footprint = ProjectPolygon(water.NodeIds, "water body", water.Id);
					if (footprint is not null)
					{
						var waterHoles = new List<Polygon>();
						if (water.InnerNodeIds.Count > 0)
						{
							foreach (long[] inner in water.InnerNodeIds)
							{
								Polygon? hole = ProjectPolygon(inner, "water body island", water.Id);
								if (hole is not null)
									waterHoles.Add(hole);
							}
							if (waterHoles.Count > 0)
								footprint = PolygonHoles.Cut(footprint, waterHoles) ?? footprint;
						}

						// Shore sits at the sampled ground; a matching basin is carved from the lowest
						// point so the surface never floats above a slope.
						double groundHeight = Math.Min(
							terrain.HeightAt(footprint.Centroid().X, footprint.Centroid().Z),
							footprint.Vertices.Min(v => terrain.HeightAt(v.X, v.Z)));
						placedWaterBodies.Add(new PlacedWaterBody(water, footprint, null, 0)
						{
							GroundHeightMeters = groundHeight,
							Holes = waterHoles
						});
					}
				}
			}
		}

		// Landuse ground patches
		if (enabledLayers.Contains(OsmLayer.Landuse))
		{
			foreach (OsmLandusePolygon area in map.LandusePolygons)
			{
				if (!PolygonInRegion(area.NodeIds))
					continue;
				Polygon? footprint = ProjectPolygon(area.NodeIds, "landuse area", area.Id);
				if (footprint is not null)
				{
					Vec3 centroid = footprint.Centroid();
					placedLanduse.Add(new PlacedLanduse(area, footprint, centroid)
					{
						GroundHeightMeters = terrain.HeightAt(centroid.X, centroid.Z)
					});
				}
			}
		}

		// Railways and tram tracks
		if (enabledLayers.Contains(OsmLayer.Roads))
		{
			foreach (OsmRailway railway in map.Railways)
			{
				Vec3[]? line = ProjectLineClipped(railway.NodeIds, "railway", railway.Id);
				if (line is null)
					continue;
				// Reference: RF/CIS tram gauge 1.520 m, European standard gauge 1.435 m.
				double gauge = railway.GaugeMeters ?? (string.Equals(railway.RailwayType, "tram", StringComparison.OrdinalIgnoreCase) ? 1.520 : 1.435);
				placedRailways.Add(new PlacedRailway(railway, line, Math.Clamp(gauge, 0.6, 3.0))
				{
					GroundProfileMeters = SampleGroundProfile(line)
				});
			}
		}

		// Barriers
		if (enabledLayers.Contains(OsmLayer.Boundaries))
		{
			foreach (OsmBarrier barrier in map.Barriers)
			{
				Vec3[]? line = ProjectLineClipped(barrier.NodeIds, "barrier", barrier.Id);
				if (line is null)
					continue;
				double defaultHeight = barrier.BarrierType.ToLowerInvariant() switch
				{
					"wall" or "retaining_wall" or "city_wall" => 2.5,
					"hedge" => 1.2,
					"guard_rail" => 0.6,
					_ => 1.8
				};
				double height = barrier.HeightMeters is > 0 ? barrier.HeightMeters.Value : defaultHeight;
				placedBarriers.Add(new PlacedBarrier(barrier, line, Math.Clamp(height, 0.3, 8))
				{
					GroundProfileMeters = SampleGroundProfile(line)
				});
			}
		}

		// Point features (signs, crossings, stops, gates, poles, entrances)
		{
			foreach (OsmPointFeature point in map.PointFeatures)
			{
				if (!enabledLayers.Contains(point.Layer))
					continue;
				if (!map.Nodes.TryGetValue(point.NodeId, out OsmNode? node))
				{
					WarnSkipped("point feature", point.Id, $"referenced node {point.NodeId} is missing");
					continue;
				}
				if (regionBounds is GeoBounds region && !region.Contains(node.Lat, node.Lon))
					continue;
				Vec3 pointPosition = projection.Project(node);
				placedPoints.Add(new PlacedPoint(point, pointPosition)
				{
					GroundHeightMeters = terrain.HeightAt(pointPosition.X, pointPosition.Z)
				});
			}
		}

		// Power lines
		if (enabledLayers.Contains(OsmLayer.PowerLines))
		{
			foreach (OsmPowerLine line in map.PowerLines)
			{
				Vec3[]? projected = ProjectLineClipped(line.NodeIds, "power line", line.Id);
				if (projected is not null)
					placedPowerLines.Add(new PlacedPowerLine(line, projected, Math.Clamp(line.HeightMeters, 2, 30))
					{
						GroundProfileMeters = SampleGroundProfile(projected)
					});
			}
		}

		// Boundaries
		if (enabledLayers.Contains(OsmLayer.Boundaries))
		{
			foreach (OsmBoundary boundary in map.Boundaries)
			{
				Vec3[]? projected = ProjectLineClipped(boundary.NodeIds, "boundary", boundary.Id);
				if (projected is not null)
					placedBoundaries.Add(new PlacedBoundary(boundary, projected));
			}
		}

		// Routes (relations) resolved over member road centrelines
		if (enabledLayers.Contains(OsmLayer.Relations))
		{
			var roadsById = new Dictionary<long, OsmRoad>();
			foreach (OsmRoad road in map.Roads)
				roadsById[road.Id] = road;

			// OSM maps each direction of a line as its own relation, so one street way is often a
			// member of two or more routes. Every exporter draws a route ribbon with the same
			// width, height and material, so a way that a previous route already covered would
			// only produce a second, identical ribbon on top of it.
			var drawnRouteWays = new HashSet<long>();
			foreach (OsmRoute route in map.Routes)
			{
				var segments = new List<Vec3[]>();
				foreach (long wayId in route.MemberWayIds)
				{
					if (!roadsById.TryGetValue(wayId, out OsmRoad? memberRoad))
						continue;
					if (!drawnRouteWays.Add(wayId))
						continue;
					Vec3[]? routeLine = ProjectLineClipped(memberRoad.NodeIds, "route segment", wayId);
					if (routeLine is null)
						continue;
					// The tile rectangle clips each member way, so a bus route that follows a road
					// across a tile boundary is cut at the boundary instead of dumping the whole
					// way (once per relation) into one tile.
					segments.Add(routeLine);
				}
				if (segments.Count > 0)
					placedRoutes.Add(new PlacedRoute(route, segments));
			}

			foreach (OsmRestriction restriction in map.Restrictions)
			{
				if (!map.Nodes.TryGetValue(restriction.ViaNodeId, out OsmNode? node))
				{
					WarnSkipped("restriction", restriction.Id, $"via node {restriction.ViaNodeId} is missing");
					continue;
				}
				if (regionBounds is GeoBounds region && !region.Contains(node.Lat, node.Lon))
					continue;
				Vec3 restrictionPosition = projection.Project(node);
				placedRestrictions.Add(new PlacedRestriction(restriction, restrictionPosition)
				{
					GroundHeightMeters = terrain.HeightAt(restrictionPosition.X, restrictionPosition.Z)
				});
			}
		}

		// Indoor mapping
		if (enabledLayers.Contains(OsmLayer.IndoorMapping))
		{
			foreach (OsmIndoorPassage passage in map.IndoorPassages)
			{
				Vec3[]? line = ProjectLineClipped(passage.NodeIds, "indoor passage", passage.Id);
				if (line is not null)
					placedIndoorPassages.Add(new PlacedIndoorPassage(passage, line, Math.Clamp(passage.WidthMeters ?? 3, 1, 12)));
			}

			foreach (OsmIndoorArea area in map.IndoorAreas)
			{
				if (!PolygonInRegion(area.NodeIds))
					continue;
				Polygon? footprint = ProjectPolygon(area.NodeIds, "indoor area", area.Id);
				if (footprint is not null)
					placedIndoorAreas.Add(new PlacedIndoorArea(area, footprint, area.LevelMeters));
			}
		}

		MapLayout layout = new MapLayout(
			placedBuildings, placedRoads, placedVegetation, warnings,
			skippedBuildings, skippedRoads, skippedVegetation,
			placedWaterBodies, placedLanduse, placedRailways, placedBarriers,
			placedPoints, placedPowerLines, placedBoundaries, placedRoutes,
			placedRestrictions, placedIndoorPassages, placedIndoorAreas,
			skippedLayerFeatures)
		{
			Terrain = terrain
		};
		layout.GroundTrees(terrain);
		return layout;
	}

	/// <summary>
	/// Average spacing between trees scattered across a wooded area, in metres. A mature
	/// crown is about 5 m across, so 7.5 m spacing reads as woodland without crowns
	/// overlapping into a single blob.
	/// </summary>
	private const double TreeSpacingMeters = 7.5;

	/// <summary>Upper bound on scattered trees per wooded area, to keep brush counts bounded.</summary>
	private const int MaxTreesPerWoodedArea = 200;

	/// <summary>
	/// Places trees on a deterministic grid inside a forest or wood footprint. A flat
	/// ground patch alone reads as bare terrain in game, so wooded areas need real trees.
	/// </summary>
			private static int AddScatteredTrees(List<PlacedVegetation> placed, OsmVegetation source, Polygon footprint, MapProjection projection, GeoBounds? regionBounds)
	{
		Vec3 centroid = footprint.Centroid();
		double minX = double.MaxValue, maxX = double.MinValue;
		double minZ = double.MaxValue, maxZ = double.MinValue;
		foreach (Vec3 vertex in footprint.Vertices)
		{
			minX = Math.Min(minX, vertex.X);
			maxX = Math.Max(maxX, vertex.X);
			minZ = Math.Min(minZ, vertex.Z);
			maxZ = Math.Max(maxZ, vertex.Z);
		}

		int stepsX = (int)Math.Ceiling((maxX - minX) * 0.5 / TreeSpacingMeters) + 1;
		int stepsZ = (int)Math.Ceiling((maxZ - minZ) * 0.5 / TreeSpacingMeters) + 1;
		int added = 0;
		for (int ix = -stepsX; ix <= stepsX && added < MaxTreesPerWoodedArea; ix++)
		{
			for (int iz = -stepsZ; iz <= stepsZ && added < MaxTreesPerWoodedArea; iz++)
			{
				double x = centroid.X + ix * TreeSpacingMeters + Jitter(ix * 73856093 ^ iz * 19349663) * TreeSpacingMeters * 0.3;
				double z = centroid.Z + iz * TreeSpacingMeters + Jitter(ix * 83492791 ^ iz * 492876863) * TreeSpacingMeters * 0.3;
				if (x < minX || x > maxX || z < minZ || z > maxZ)
					continue;
				if (!ContainsXZ(footprint, x, z))
					continue;

				// A large wood polygon can cross several tiles. Only keep the trees that
				// belong to the region being exported so tiles do not duplicate a forest.
				if (regionBounds is GeoBounds region)
				{
					(double lon, double lat) = projection.Unproject(new Vec3(x, 0, z));
					if (!region.Contains(lat, lon))
						continue;
				}

				placed.Add(new PlacedVegetation(source, new Vec3(x, 0, z), null, VegetationType.Tree));
				added++;
			}
		}

		// Very small wooded areas can miss every grid point; keep one tree instead of none.
		// Keep the region filter here too: otherwise the centroid tree would be copied into
		// every tile that touches the polygon even when the centroid belongs to another tile.
		if (added == 0)
		{
			bool centroidInRegion = true;
			if (regionBounds is GeoBounds region)
			{
				(double lon, double lat) = projection.Unproject(centroid);
				centroidInRegion = region.Contains(lat, lon);
			}
			if (centroidInRegion)
			{
				placed.Add(new PlacedVegetation(source, centroid, null, VegetationType.Tree));
				added = 1;
			}
		}

		return added;
	}

	/// <summary>Placed trees inside a wooded patch, each grounded on the sampled terrain.</summary>
	private void GroundTrees(TerrainElevation terrain)
	{
		var grounded = new List<PlacedVegetation>(Vegetation.Count);
		foreach (PlacedVegetation veg in Vegetation)
		{
			grounded.Add(veg.Type == VegetationType.Tree && veg.GroundHeightMeters == 0
				? new PlacedVegetation(veg.Source, veg.Position, veg.Footprint, veg.Type)
				{
					GroundHeightMeters = terrain.HeightAt(veg.Position.X, veg.Position.Z)
				}
				: veg);
		}
		Vegetation = grounded;
	}

	/// <summary>Deterministic pseudo-random value in [-1, 1].</summary>
	private static double Jitter(int seed)
	{
		unchecked
		{
			uint hash = (uint)(seed * (int)0x9E3779B1);
			hash ^= hash >> 15;
			hash *= 0x85EBCA6B;
			hash ^= hash >> 13;
			hash *= 0xC2B2AE35;
			hash ^= hash >> 16;
			return hash / (double)uint.MaxValue * 2.0 - 1.0;
		}
	}

	/// <summary>Ray-cast point-in-polygon test on the X/Z plane.</summary>
	private static bool ContainsXZ(Polygon polygon, double x, double z)
	{
		bool inside = false;
		for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
		{
			Vec3 a = polygon.At(i);
			Vec3 b = polygon.At(j);
			if ((a.Z > z) != (b.Z > z) && x < (b.X - a.X) * (z - a.Z) / (b.Z - a.Z) + a.X)
				inside = !inside;
		}

		return inside;
	}

	private static double GetRoadWidth(OsmRoad road)
	{
		// Explicit width tag takes precedence
		if (road.Width.HasValue)
			return road.Width.Value;

		// Estimate from lanes using real lane widths for the road class
		if (road.Lanes.HasValue && road.Lanes.Value > 0)
			return road.Lanes.Value * RealisticDimensions.LaneWidthMeters(road.HighwayType);

		// Default carriageway/path widths by highway type (metres, see RealisticDimensions)
		return RealisticDimensions.DefaultRoadWidthMeters(road.HighwayType);
	}
}
