namespace Osm2ValveMaps.Core;

/// <summary>One output region produced by the budget-aware tiler.</summary>
public sealed record MapTile(
	string Name,
	int Index,
	GeoBounds Bounds,
	int BuildingCount,
	int EstimatedFaceDefinitions,
	bool ExceedsBudget)
{
	/// <summary>Solid world brushes the tile exports.</summary>
	public int EstimatedBrushes { get; init; }

	/// <summary>Source face-plane definitions the tile's geometry produces.</summary>
	public int EstimatedPlaneDefinitions { get; init; }

	/// <summary>Estimated GoldSrc collision-hull clipnodes for the tile.</summary>
	public int EstimatedClipnodes { get; init; }

	/// <summary>True when the tile's estimated clipnodes exceed the safe share of the compiler ceiling.</summary>
	public bool ExceedsClipnodeBudget { get; init; }
}

/// <summary>A deterministic guillotine partition of the requested region into compile-sized tiles.</summary>
public sealed record MapTilePlan(
	GeoBounds Region,
	int FaceBudget,
	IReadOnlyList<MapTile> Tiles)
{
	public const int ShellFaceDefinitions = 36; // Six boxes, six faces each.

	/// <summary>Clipnode ceiling a single tile is allowed to plan for (75% of the stock 32,767).</summary>
	public int ClipnodeBudget { get; init; } = (int)(ClipnodeEstimate.GoldSrcLimit * ClipnodeEstimate.SafeFraction);

	public IEnumerable<MapTile> OverBudgetTiles => Tiles.Where(tile => tile.ExceedsBudget || tile.ExceedsClipnodeBudget);
}

/// <summary>
/// Splits a geographic region by feature position until every tile fits both the face-plane
/// budget and the GoldSrc collision-hull clipnode budget.
/// </summary>
/// <remarks>
/// The clipnode estimate is the binding constraint for dense urban extracts: hull 1-3 overflow
/// long before the 65,535-face ceiling, so faces are only a secondary guard. The estimate is
/// measured on the built layout, so roads, railways and every other solid layer count toward the
/// budget; a buildings-only estimate lets through tiles that fail with MAX_MAP_CLIPNODES.
/// <para>The split boundary is chosen on whichever cost is over its budget: face count alone
/// points at a different boundary than plane count whenever sparse buildings sit beside dense
/// road prisms, and splitting on the wrong one produces tiles that still overrun.</para>
/// </remarks>
public static class TilePlanner
{
	private const int MaximumDepth = 64;

	private sealed record FeatureCost(double Lat, double Lon);

	public static MapTilePlan Plan(OsmMap map, MapOptions options, int faceBudget, int? clipnodeBudget = null)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentNullException.ThrowIfNull(options);
		if (faceBudget <= MapTilePlan.ShellFaceDefinitions)
			throw new ArgumentOutOfRangeException(nameof(faceBudget), $"Face budget must exceed the shell overhead of {MapTilePlan.ShellFaceDefinitions} faces.");

		int resolvedClipnodeBudget = clipnodeBudget ?? (int)(ClipnodeEstimate.GoldSrcLimit * ClipnodeEstimate.SafeFraction);
		if (resolvedClipnodeBudget <= 0)
			throw new ArgumentOutOfRangeException(nameof(clipnodeBudget), "Clipnode budget must be positive.");

		options.Validate();
		GeoBounds region = options.Bounds ?? map.Bounds;
		if (!region.IsValid)
			throw new ArgumentException("The tiling region is not a valid geographic box.", nameof(options));

		var projection = new MapProjection(region.CenterLat, region.CenterLon, options.RotationDegrees);
		MapLayout layout = MapLayout.Build(map, projection, region, options.ImportRoads, options.ImportVegetation, options.Layers);

		// Every placed feature that becomes a world brush stands in for one split position: the
		// boundary must be able to fall between two features wherever the cost actually is.
		var features = new List<FeatureCost>(layout.Buildings.Count);
		foreach (PlacedBuilding building in layout.Buildings)
		{
			(double lat, double lon) = RegionGeometry.GetCentroid(map, building.Source);
			features.Add(new FeatureCost(lat, lon));
		}

		foreach (PlacedRoad road in layout.Roads)
		{
			foreach (Vec3 point in road.Centerline)
			{
				(double longitude, double latitude) = projection.Unproject(point);
				features.Add(new FeatureCost(latitude, longitude));
			}
		}

		// Trees scattered across a park are individual world brushes; they need split
		// positions of their own or a dense wood stays inside one oversized tile.
		foreach (PlacedVegetation vegetation in layout.Vegetation)
		{
			if (vegetation.Type == VegetationType.Tree)
			{
				(double longitude, double latitude) = projection.Unproject(vegetation.Position);
				features.Add(new FeatureCost(latitude, longitude));
			}
			else if (vegetation.Footprint is not null)
			{
				foreach (Vec3 vertex in vegetation.Footprint.Vertices)
				{
					(double longitude, double latitude) = projection.Unproject(vertex);
					features.Add(new FeatureCost(latitude, longitude));
				}
			}
		}

		foreach ((Vec3[] points, _) in EnumerateLineFeatures(layout))
		{
			foreach (Vec3 point in points)
			{
				(double longitude, double latitude) = projection.Unproject(point);
				features.Add(new FeatureCost(latitude, longitude));
			}
		}

		var leaves = new List<(GeoBounds Bounds, int Features)>();
		Split(bounds: region, features, layout, projection, leaves, depth: 0, faceBudget, resolvedClipnodeBudget);

		var ordered = leaves
			.OrderBy(leaf => leaf.Bounds.CenterLat)
			.ThenBy(leaf => leaf.Bounds.CenterLon)
			.ToArray();

		var tiles = new MapTile[ordered.Length];
		for (int i = 0; i < ordered.Length; i++)
		{
			GeoBounds bounds = ordered[i].Bounds;
			TileCostEstimator.Cost cost = TileCostEstimator.Estimate(layout, bounds, projection);
			int faces = MapTilePlan.ShellFaceDefinitions + CountTileFaces(layout, projection, bounds);
			string name = $"tile_{i + 1:000}";
			tiles[i] = new MapTile(name, i + 1, bounds, CountTileBuildings(layout, projection, bounds), faces, faces > faceBudget)
			{
				EstimatedBrushes = cost.Brushes,
				EstimatedPlaneDefinitions = cost.Planes,
				EstimatedClipnodes = cost.Clipnodes,
				ExceedsClipnodeBudget = cost.Clipnodes > resolvedClipnodeBudget,
			};
		}

		return new MapTilePlan(region, faceBudget, tiles) { ClipnodeBudget = resolvedClipnodeBudget };
	}

	private static void Split(
		GeoBounds bounds,
		IReadOnlyList<FeatureCost> features,
		MapLayout layout,
		MapProjection projection,
		List<(GeoBounds Bounds, int Features)> leaves,
		int depth,
		int faceBudget,
		int clipnodeBudget)
	{
		TileCostEstimator.Cost cost = TileCostEstimator.Estimate(layout, bounds, projection);
		int faces = MapTilePlan.ShellFaceDefinitions + CountTileFaces(layout, projection, bounds);
		bool overClipped = cost.Clipnodes > clipnodeBudget;
		bool overFaced = faces > faceBudget;

		if ((!overClipped && !overFaced) || features.Count <= 1 || depth >= MaximumDepth)
		{
			leaves.Add((bounds, features.Count));
			return;
		}

		// Walk the axis the failing cost actually spreads along: faces sit with the buildings,
		// clipnodes sit with whichever brush-producing layer is densest.
		SplitAxis primary = ChooseAxis(bounds);
		SplitAxis secondary = primary == SplitAxis.Latitude ? SplitAxis.Longitude : SplitAxis.Latitude;
		foreach (SplitAxis axis in new[] { primary, secondary })
		{
			if (!TrySplitByAxis(bounds, features, axis, out GeoBounds lower, out GeoBounds upper, out IReadOnlyList<FeatureCost> lowerFeatures, out IReadOnlyList<FeatureCost> upperFeatures))
				continue;

			Split(lower, lowerFeatures, layout, projection, leaves, depth + 1, faceBudget, clipnodeBudget);
			Split(upper, upperFeatures, layout, projection, leaves, depth + 1, faceBudget, clipnodeBudget);
			return;
		}

		leaves.Add((bounds, features.Count));
	}

	private enum SplitAxis
	{
		Latitude,
		Longitude
	}

	private static SplitAxis ChooseAxis(GeoBounds bounds)
	{
		double longitudeFactor = Math.Cos(bounds.CenterLat * Math.PI / 180.0);
		return bounds.HeightDegrees >= bounds.WidthDegrees * longitudeFactor
			? SplitAxis.Latitude
			: SplitAxis.Longitude;
	}

	private static bool TrySplitByAxis(
		GeoBounds bounds,
		IReadOnlyList<FeatureCost> features,
		SplitAxis axis,
		out GeoBounds lower,
		out GeoBounds upper,
		out IReadOnlyList<FeatureCost> lowerFeatures,
		out IReadOnlyList<FeatureCost> upperFeatures)
	{
		lower = default;
		upper = default;
		lowerFeatures = Array.Empty<FeatureCost>();
		upperFeatures = Array.Empty<FeatureCost>();
		if (features.Count < 2)
			return false;

		FeatureCost[] sorted = features
			.OrderBy(item => axis == SplitAxis.Latitude ? item.Lat : item.Lon)
			.ThenBy(item => axis == SplitAxis.Latitude ? item.Lon : item.Lat)
			.ToArray();

		// Halve the feature list: a positional median splits the geometry even when the cost is
		// carried by road vertices that no building count reflects.
		int middle = sorted.Length / 2;
		double boundary = (Coordinate(sorted[middle - 1], axis) + Coordinate(sorted[middle], axis)) * 0.5;
		if (!IsInterior(bounds, axis, boundary))
			return false;

		lower = SliceLower(bounds, axis, boundary);
		upper = SliceUpper(bounds, axis, boundary);
		lowerFeatures = sorted.Take(middle).ToArray();
		upperFeatures = sorted.Skip(middle).ToArray();
		return lowerFeatures.Count > 0 && upperFeatures.Count > 0;
	}

	private static double Coordinate(FeatureCost cost, SplitAxis axis)
		=> axis == SplitAxis.Latitude ? cost.Lat : cost.Lon;

	private static bool IsInterior(GeoBounds bounds, SplitAxis axis, double value)
		=> axis == SplitAxis.Latitude
			? value > bounds.MinLat && value < bounds.MaxLat
			: value > bounds.MinLon && value < bounds.MaxLon;

	private static GeoBounds SliceLower(GeoBounds bounds, SplitAxis axis, double boundary)
		=> axis == SplitAxis.Latitude ? bounds with { MaxLat = boundary } : bounds with { MaxLon = boundary };

	private static GeoBounds SliceUpper(GeoBounds bounds, SplitAxis axis, double boundary)
		=> axis == SplitAxis.Latitude ? bounds with { MinLat = boundary } : bounds with { MinLon = boundary };

	/// <summary>Buildings whose centroid falls inside a tile, for the manifest's building count.</summary>
	private static int CountTileBuildings(MapLayout layout, MapProjection projection, GeoBounds bounds)
	{
		var region = TileCostEstimator.TileRegion.FromBounds(bounds, projection);
		int count = 0;
		foreach (PlacedBuilding building in layout.Buildings)
		{
			if (region.Contains(building.Footprint.Centroid()))
				count++;
		}

		return count;
	}

	/// <summary>Face definitions of the buildings inside a tile, matching the old face budget.</summary>
	private static int CountTileFaces(MapLayout layout, MapProjection projection, GeoBounds bounds)
	{
		var region = TileCostEstimator.TileRegion.FromBounds(bounds, projection);
		int faces = 0;
		foreach (PlacedBuilding building in layout.Buildings)
		{
			if (!region.Contains(building.Footprint.Centroid()))
				continue;

			faces += building.Parts.Sum(part => part.Count + 2);
		}

		return faces;
	}

	/// <summary>Line-shaped placed features, flattened to their projected vertices.</summary>
	private static IEnumerable<(Vec3[] Points, int Weight)> EnumerateLineFeatures(MapLayout layout)
	{
		foreach (PlacedWaterBody water in layout.WaterBodies)
			if (water.Centerline is not null)
				yield return (water.Centerline, 1);

		foreach (PlacedRailway railway in layout.Railways)
			yield return (railway.Centerline, 3);

		foreach (PlacedBarrier barrier in layout.Barriers)
			yield return (barrier.Centerline, 1);

		foreach (PlacedPowerLine line in layout.PowerLines)
			yield return (line.Centerline, 1);

		foreach (PlacedBoundary boundary in layout.Boundaries)
			yield return (boundary.Centerline, 1);

		foreach (PlacedRoute route in layout.Routes)
			foreach (Vec3[] segment in route.Segments)
				yield return (segment, 1);

		foreach (PlacedIndoorPassage passage in layout.IndoorPassages)
			yield return (passage.Centerline, 3);
	}
}
