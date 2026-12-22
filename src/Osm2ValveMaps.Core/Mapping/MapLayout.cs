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

/// <summary>All valid building geometry projected and decomposed, ready for an exporter.</summary>
public sealed class MapLayout
{
	private const double DuplicateVertexTolerance = 1e-7;

	public MapLayout(IReadOnlyList<PlacedBuilding> buildings, IReadOnlyList<string> warnings, int skippedBuildings)
	{
		Buildings = buildings;
		Warnings = warnings;
		SkippedBuildings = skippedBuildings;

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
	}

	public IReadOnlyList<PlacedBuilding> Buildings { get; }
	public IReadOnlyList<string> Warnings { get; }
	public int SkippedBuildings { get; }
	public double MinX { get; }
	public double MaxX { get; }
	public double MinZ { get; }
	public double MaxZ { get; }
	public double MaxHeight { get; }
	public bool IsEmpty => Buildings.Count == 0;

	public static MapLayout Build(OsmMap map, MapProjection projection, GeoBounds? regionBounds = null)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentNullException.ThrowIfNull(projection);
		var placed = new List<PlacedBuilding>();
		var warnings = new List<string>();
		int skipped = 0;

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
				skipped++;
				continue;
			}

			Polygon footprint = new Polygon(projected.ToArray()).EnsureCcw();
			Polygon? simplified = footprint.SimplifyCollinear(ConvexPartitioner.DefaultCollinearTolerance);
			if (simplified is null)
			{
				warnings.Add($"Skipped building way {building.Id}: footprint is degenerate.");
				skipped++;
				continue;
			}

			footprint = simplified.EnsureCcw();
			if (footprint.SignedArea() <= ConvexPartitioner.DefaultCollinearTolerance)
			{
				warnings.Add($"Skipped building way {building.Id}: footprint has no area.");
				skipped++;
				continue;
			}

			List<Polygon> parts = ConvexPartitioner.Partition(footprint);
			if (parts.Count == 0)
			{
				warnings.Add($"Skipped building way {building.Id}: could not decompose footprint into convex pieces.");
				skipped++;
				continue;
			}

			placed.Add(new PlacedBuilding(building, footprint, parts));
		}

		return new MapLayout(placed, warnings, skipped);
	}
}
