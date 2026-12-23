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
}

/// <summary>A road centreline projected to local map metres with computed width.</summary>
public sealed class PlacedRoad
{
	public PlacedRoad(OsmRoad source, Vec3[] centerline, double width)
	{
		Source = source;
		Centerline = centerline;
		Width = width;
	}

	public OsmRoad Source { get; }
	public Vec3[] Centerline { get; }
	public double Width { get; }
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
		int skippedVegetation)
	{
		Buildings = buildings;
		Roads = roads;
		Vegetation = vegetation;
		Warnings = warnings;
		SkippedBuildings = skippedBuildings;
		SkippedRoads = skippedRoads;
		SkippedVegetation = skippedVegetation;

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
	}

	public IReadOnlyList<PlacedBuilding> Buildings { get; }
	public IReadOnlyList<PlacedRoad> Roads { get; }
	public IReadOnlyList<PlacedVegetation> Vegetation { get; }
	public IReadOnlyList<string> Warnings { get; }
	public int SkippedBuildings { get; }
	public int SkippedRoads { get; }
	public int SkippedVegetation { get; }
	public double MinX { get; }
	public double MaxX { get; }
	public double MinZ { get; }
	public double MaxZ { get; }
	public double MaxHeight { get; }
	public bool IsEmpty => Buildings.Count == 0 && Roads.Count == 0 && Vegetation.Count == 0;

	public static MapLayout Build(
		OsmMap map,
		MapProjection projection,
		GeoBounds? regionBounds = null,
		bool importRoads = true,
		bool importVegetation = true)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentNullException.ThrowIfNull(projection);
		var placedBuildings = new List<PlacedBuilding>();
		var placedRoads = new List<PlacedRoad>();
		var placedVegetation = new List<PlacedVegetation>();
		var warnings = new List<string>();
		int skippedBuildings = 0;
		int skippedRoads = 0;
		int skippedVegetation = 0;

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

			placedBuildings.Add(new PlacedBuilding(building, footprint, parts));
		}

		// Process roads
		IEnumerable<OsmRoad> roadsToProcess = importRoads ? map.Roads : Array.Empty<OsmRoad>();
		foreach (OsmRoad road in roadsToProcess)
		{
			if (regionBounds is GeoBounds region)
			{
				// Check if road centerline midpoint is in region
				var midNode = road.NodeIds[road.NodeIds.Length / 2];
				if (!map.Nodes.TryGetValue(midNode, out OsmNode? node) || !region.Contains(node.Lat, node.Lon))
					continue;
			}

			var projected = new List<Vec3>(road.NodeIds.Length);
			foreach (long nodeId in road.NodeIds)
			{
				if (!map.Nodes.TryGetValue(nodeId, out OsmNode? node))
				{
					warnings.Add($"Skipped road way {road.Id}: referenced node {nodeId} is missing.");
					skippedRoads++;
					projected.Clear();
					break;
				}
				Vec3 point = projection.Project(node);
				if (projected.Count == 0 || Vec3.DistanceXZ(projected[^1], point) > DuplicateVertexTolerance)
					projected.Add(point);
			}

			if (projected.Count < 2)
			{
				if (projected.Count > 0)
				{
					warnings.Add($"Skipped road way {road.Id}: centerline collapses to fewer than two distinct points.");
					skippedRoads++;
				}
				continue;
			}

			double width = GetRoadWidth(road);
			placedRoads.Add(new PlacedRoad(road, projected.ToArray(), width));
		}

		// Process vegetation
		IEnumerable<OsmVegetation> vegetationToProcess = importVegetation ? map.Vegetation : Array.Empty<OsmVegetation>();
		foreach (OsmVegetation veg in vegetationToProcess)
		{
			if (veg.NodeIds.Length == 1)
			{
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
				placedVegetation.Add(new PlacedVegetation(veg, position, null, veg.Type));
			}
			else if (veg.NodeIds.Length >= 3)
			{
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
				placedVegetation.Add(new PlacedVegetation(veg, centroid, footprint, veg.Type));

				// A flat ground patch alone is barely visible, so wooded areas also get
				// individual trees scattered deterministically across their footprint.
				if (veg.Type is VegetationType.Forest or VegetationType.Wood)
					AddScatteredTrees(placedVegetation, veg, footprint);
			}
		}

		return new MapLayout(placedBuildings, placedRoads, placedVegetation, warnings, skippedBuildings, skippedRoads, skippedVegetation);
	}

	/// <summary>Average spacing between trees scattered across a wooded area, in metres.</summary>
	private const double TreeSpacingMeters = 9.0;

	/// <summary>Upper bound on scattered trees per wooded area, to keep brush counts bounded.</summary>
	private const int MaxTreesPerWoodedArea = 200;

	/// <summary>
	/// Places trees on a deterministic grid inside a forest or wood footprint. A flat
	/// ground patch alone reads as bare terrain in game, so wooded areas need real trees.
	/// </summary>
	private static int AddScatteredTrees(List<PlacedVegetation> placed, OsmVegetation source, Polygon footprint)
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

				placed.Add(new PlacedVegetation(source, new Vec3(x, 0, z), null, VegetationType.Tree));
				added++;
			}
		}

		// Very small wooded areas can miss every grid point; keep one tree instead of none.
		if (added == 0)
		{
			placed.Add(new PlacedVegetation(source, centroid, null, VegetationType.Tree));
			added = 1;
		}

		return added;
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

		// Estimate from lanes
		if (road.Lanes.HasValue && road.Lanes.Value > 0)
		{
			double laneWidth = road.HighwayType switch
			{
				"motorway" or "trunk" or "primary" => 3.5,
				"secondary" or "tertiary" => 3.25,
				_ => 3.0
			};
			return road.Lanes.Value * laneWidth;
		}

		// Default widths by highway type (metres)
		return road.HighwayType switch
		{
			"motorway" => 12.0,
			"trunk" => 10.0,
			"primary" => 8.0,
			"secondary" => 7.0,
			"tertiary" => 6.0,
			"motorway_link" or "trunk_link" or "primary_link" or "secondary_link" or "tertiary_link" => 4.0,
			"residential" => 5.5,
			"service" => 4.0,
			"unclassified" or "road" => 5.0,
			"footway" or "cycleway" or "path" or "pedestrian" => 2.0,
			"steps" => 1.5,
			"track" => 3.0,
			"bridleway" => 2.5,
			_ => 4.0
		};
	}
}
