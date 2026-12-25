namespace Osm2ValveMaps.Core;

/// <summary>
/// Counts the solid collision brushes and estimates the GoldSrc face planes and clipnodes a
/// rectangular region will produce. Tiles are split from the fully built layout rather than from
/// buildings alone: roads, railways, barriers and the other layer prisms are emitted as world
/// brushes too, and on real extracts they outweigh the shell by an order of magnitude, so a
/// buildings-only estimate reproduces the tile that fails with MAX_MAP_CLIPNODES.
/// </summary>
/// <remarks>
/// The counts mirror <c>MapExporter</c>: each building part is one prism, each road centreline
/// segment is one box, each ribbon segment is one prism, and the six shell boxes are shared by the
/// whole tile. Point features become small prop brushes. Clipnodes are derived from the plane
/// count, not the brush count, because the compiler cost tracks triangle density rather than
/// brush number (see <see cref="ClipnodeEstimate"/>).
/// </remarks>
public static class TileCostEstimator
{
	/// <summary>Brushes produced by the six shell boxes (sky walls plus ground).</summary>
	public const int ShellBrushes = 6;

	/// <summary>Face planes the six shell boxes contribute (six per box).</summary>
	public const int ShellPlanes = ShellBrushes * 6;

	/// <summary>Safety factor for exporter-side convex splitting of concave footprints.</summary>
	public const double SplitFactor = 1.15;

	/// <summary>Brushes, source face planes and clipnodes for one candidate tile.</summary>
	public readonly record struct Cost(int Brushes, int Planes, int Clipnodes);

	/// <summary>Counts the solid brushes and face planes inside a projected region.</summary>
	private static (int Brushes, int Planes) Count(MapLayout layout, TileRegion region)
	{
		ArgumentNullException.ThrowIfNull(layout);

		int brushes = ShellBrushes;
		int planes = ShellPlanes;

		foreach (PlacedBuilding building in layout.Buildings)
		{
			if (!region.Contains(building.Footprint.Centroid()))
				continue;

			// Building parts are prisms of 6 + 2·(sides - 3) corners; the exporter writes one plane
			// per corner, which the MAP summary reports as plane definitions.
			int parts = Math.Max(1, (int)Math.Ceiling(building.Parts.Count * SplitFactor));
			brushes += parts;
			planes += building.Parts.Sum(part => Math.Max(4, part.Count + 2));
		}

		foreach (PlacedRoad road in layout.Roads)
		{
			if (!ContainsMidpoint(region, road.Centerline))
				continue;

			int segments = Math.Max(1, road.Centerline.Length - 1);
			brushes += segments;
			planes += segments * 6;
		}

		foreach (PlacedWaterBody water in layout.WaterBodies)
		{
			if (water.Footprint is not null && region.Contains(water.Footprint.Centroid()))
			{
				brushes += (int)Math.Ceiling(SplitFactor);
				planes += Math.Max(4, water.Footprint.Count + 2);
			}

			if (water.Centerline is not null && ContainsMidpoint(region, water.Centerline))
			{
				int segments = Math.Max(1, water.Centerline.Length - 1);
				brushes += segments;
				planes += segments * 6;
			}
		}

		foreach (PlacedLanduse area in layout.Landuse)
		{
			if (!region.Contains(area.Centroid))
				continue;

			brushes += (int)Math.Ceiling(SplitFactor);
			planes += Math.Max(4, area.Footprint.Count + 2);
		}

		foreach (PlacedRailway railway in layout.Railways)
		{
			if (!ContainsMidpoint(region, railway.Centerline))
				continue;

			int segments = Math.Max(1, railway.Centerline.Length - 1);
			int perSegment = MapExporter.RailwayBrushCount(railway.Source.RailwayType);
			brushes += perSegment * segments;
			planes += perSegment * segments * 6;
		}

		foreach (PlacedBarrier barrier in layout.Barriers)
		{
			if (!ContainsMidpoint(region, barrier.Centerline))
				continue;

			int segments = Math.Max(1, barrier.Centerline.Length - 1);
			brushes += segments;
			planes += segments * 6;
		}

		foreach (PlacedPowerLine line in layout.PowerLines)
		{
			if (!ContainsMidpoint(region, line.Centerline))
				continue;

			int segments = Math.Max(1, line.Centerline.Length - 1);
			brushes += segments;
			planes += segments * 6;
		}

		foreach (PlacedBoundary boundary in layout.Boundaries)
		{
			if (!ContainsMidpoint(region, boundary.Centerline))
				continue;

			int segments = Math.Max(1, boundary.Centerline.Length - 1);
			brushes += segments;
			planes += segments * 6;
		}

		foreach (PlacedRoute route in layout.Routes)
		{
			foreach (Vec3[] segment in route.Segments)
			{
				if (!ContainsMidpoint(region, segment))
					continue;

				int pieces = Math.Max(1, segment.Length - 1);
				brushes += pieces;
				planes += pieces * 6;
			}
		}

		foreach (PlacedIndoorPassage passage in layout.IndoorPassages)
		{
			if (!ContainsMidpoint(region, passage.Centerline))
				continue;

			int segments = Math.Max(1, passage.Centerline.Length - 1);
			brushes += 3 * segments;
			planes += 3 * segments * 6;
		}

		foreach (PlacedIndoorArea area in layout.IndoorAreas)
		{
			if (!region.Contains(area.Footprint.Centroid()))
				continue;

			brushes += (int)Math.Ceiling(SplitFactor);
			planes += Math.Max(4, area.Footprint.Count + 2);
		}

		foreach (PlacedPoint point in layout.Points)
		{
			if (!region.Contains(point.Position))
				continue;

			brushes++;
			planes += 6;
		}

		foreach (PlacedRestriction restriction in layout.Restrictions)
		{
			if (!region.Contains(restriction.Position))
				continue;

			brushes++;
			planes += 6;
		}

		// Vegetation is exported as world geometry too: every tree becomes a trunk plus one
		// octagonal frustum per canopy tier (RealisticDimensions.TreeBrushCount), and every
		// area patch one convex prism. Omitting them undercounted a park-heavy tile by an
		// order of magnitude.
		foreach (PlacedVegetation vegetation in layout.Vegetation)
		{
			if (vegetation.Type == VegetationType.Tree)
			{
				if (!region.Contains(vegetation.Position))
					continue;

				brushes += RealisticDimensions.TreeBrushCount;
				planes += RealisticDimensions.TreeBrushCount * 10;
			}
			else if (vegetation.Footprint is not null)
			{
				if (!region.Contains(vegetation.Footprint.Centroid()))
					continue;

				IReadOnlyList<Polygon> parts = ConvexPartitioner.Partition(vegetation.Footprint.EnsureCcw());
				int count = Math.Max(1, parts.Count);
				brushes += count;
				planes += parts.Count == 0
					? Math.Max(4, vegetation.Footprint.Count + 2)
					: parts.Sum(part => part.Count + 2);
			}
		}

		return (brushes, planes);
	}

	/// <summary>
	/// True when the centreline's middle vertex falls inside the region, matching the
	/// midpoint rule <see cref="MapLayout"/> uses to assign a line feature to one tile.
	/// </summary>
	private static bool ContainsMidpoint(TileRegion region, Vec3[] points)
		=> points.Length > 0 && region.Contains(points[points.Length / 2]);

	/// <summary>Estimates brushes, planes and clipnodes for the part of a layout inside a projected region.</summary>
	public static Cost Estimate(MapLayout layout, GeoBounds bounds, MapProjection projection)
	{
		ArgumentNullException.ThrowIfNull(layout);
		ArgumentNullException.ThrowIfNull(projection);

		// A rotation makes the geographic box non-axis-aligned in projected space, so test each
		// feature against the projected bounding rectangle of the region's corner points.
		TileRegion region = TileRegion.FromBounds(bounds, projection);
		(int brushes, int planes) = Count(layout, region);
		return new Cost(brushes, planes, ClipnodeEstimate.Estimate(planes));
	}

	/// <summary>Axis-aligned rectangle in projected map space (X east, Z north); shared with the tile splitter.</summary>
	public readonly record struct TileRegion(double MinX, double MaxX, double MinZ, double MaxZ)
	{
		public static TileRegion FromBounds(GeoBounds bounds, MapProjection projection)
		{
			Vec3 a = projection.Project(bounds.MinLon, bounds.MinLat);
			Vec3 b = projection.Project(bounds.MaxLon, bounds.MinLat);
			Vec3 c = projection.Project(bounds.MinLon, bounds.MaxLat);
			Vec3 d = projection.Project(bounds.MaxLon, bounds.MaxLat);
			double minX = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
			double maxX = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
			double minZ = Math.Min(Math.Min(a.Z, b.Z), Math.Min(c.Z, d.Z));
			double maxZ = Math.Max(Math.Max(a.Z, b.Z), Math.Max(c.Z, d.Z));
			return new TileRegion(minX, maxX, minZ, maxZ);
		}

		public bool Contains(Vec3 point)
			=> point.X >= MinX && point.X <= MaxX && point.Z >= MinZ && point.Z <= MaxZ;

		/// <summary>True when any vertex of a centreline falls inside the region.</summary>
		public bool ContainsAny(Vec3[] points)
		{
			foreach (Vec3 point in points)
				if (Contains(point))
					return true;
			return false;
		}
	}
}
