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
/// Splits a geographic region by building centroid until every tile fits both the face-plane
/// budget and the GoldSrc collision-hull clipnode budget.
/// </summary>
/// <remarks>
/// The clipnode estimate is the binding constraint for dense urban extracts: hull 1-3 overflow
/// long before the 65,535-face ceiling, so faces are only a secondary guard. The estimate is
/// measured on the built layout, so roads, railways and every other solid layer count toward the
/// budget; a buildings-only estimate lets through tiles that fail with MAX_MAP_CLIPNODES.
/// </remarks>
public static class TilePlanner
{
	private const int MaximumDepth = 64;

	private sealed record BuildingCost(double Lat, double Lon, int Faces);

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

		var costs = new List<BuildingCost>(layout.Buildings.Count);
		foreach (PlacedBuilding building in layout.Buildings)
		{
			(double lat, double lon) = RegionGeometry.GetCentroid(map, building.Source);
			int faces = building.Parts.Sum(part => part.Count + 2);
			costs.Add(new BuildingCost(lat, lon, faces));
		}

		var leaves = new List<(GeoBounds Bounds, IReadOnlyList<BuildingCost> Buildings)>();
		Split(bounds: region, costs, layout, projection, leaves, depth: 0, faceBudget, resolvedClipnodeBudget);

		var ordered = leaves
			.OrderBy(leaf => leaf.Bounds.CenterLat)
			.ThenBy(leaf => leaf.Bounds.CenterLon)
			.ToArray();

		var tiles = new MapTile[ordered.Length];
		for (int i = 0; i < ordered.Length; i++)
		{
			(GeoBounds bounds, IReadOnlyList<BuildingCost> buildings) = ordered[i];
			int faces = MapTilePlan.ShellFaceDefinitions + buildings.Sum(item => item.Faces);
			TileCostEstimator.Cost cost = TileCostEstimator.Estimate(layout, bounds, projection);
			string name = $"tile_{i + 1:000}";
			tiles[i] = new MapTile(name, i + 1, bounds, buildings.Count, faces, faces > faceBudget)
			{
				EstimatedBrushes = cost.Brushes,
				EstimatedClipnodes = cost.Clipnodes,
				ExceedsClipnodeBudget = cost.Clipnodes > resolvedClipnodeBudget,
			};
		}

		return new MapTilePlan(region, faceBudget, tiles) { ClipnodeBudget = resolvedClipnodeBudget };
	}

	private static void Split(
		GeoBounds bounds,
		IReadOnlyList<BuildingCost> buildings,
		MapLayout layout,
		MapProjection projection,
		List<(GeoBounds Bounds, IReadOnlyList<BuildingCost> Buildings)> leaves,
		int depth,
		int faceBudget,
		int clipnodeBudget)
	{
		int faces = MapTilePlan.ShellFaceDefinitions + buildings.Sum(item => item.Faces);
		TileCostEstimator.Cost cost = TileCostEstimator.Estimate(layout, bounds, projection);

		bool overBudget = faces > faceBudget || cost.Clipnodes > clipnodeBudget;
		if (!overBudget || buildings.Count <= 1 || depth >= MaximumDepth)
		{
			leaves.Add((bounds, buildings));
			return;
		}

		SplitAxis axis = ChooseAxis(bounds);
		if (!TrySplitByAxis(bounds, buildings, axis, faceBudget, clipnodeBudget, out GeoBounds lower, out GeoBounds upper,
			out IReadOnlyList<BuildingCost> lowerBuildings, out IReadOnlyList<BuildingCost> upperBuildings))
		{
			axis = axis == SplitAxis.Latitude ? SplitAxis.Longitude : SplitAxis.Latitude;
			if (!TrySplitByAxis(bounds, buildings, axis, faceBudget, clipnodeBudget, out lower, out upper, out lowerBuildings, out upperBuildings))
			{
				leaves.Add((bounds, buildings));
				return;
			}
		}

		Split(lower, lowerBuildings, layout, projection, leaves, depth + 1, faceBudget, clipnodeBudget);
		Split(upper, upperBuildings, layout, projection, leaves, depth + 1, faceBudget, clipnodeBudget);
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
		IReadOnlyList<BuildingCost> buildings,
		SplitAxis axis,
		int faceBudget,
		int clipnodeBudget,
		out GeoBounds lower,
		out GeoBounds upper,
		out IReadOnlyList<BuildingCost> lowerBuildings,
		out IReadOnlyList<BuildingCost> upperBuildings)
	{
		lower = default;
		upper = default;
		lowerBuildings = Array.Empty<BuildingCost>();
		upperBuildings = Array.Empty<BuildingCost>();
		if (buildings.Count < 2)
			return false;

		BuildingCost[] sorted = buildings
			.OrderBy(item => axis == SplitAxis.Latitude ? item.Lat : item.Lon)
			.ThenBy(item => axis == SplitAxis.Latitude ? item.Lon : item.Lat)
			.ToArray();

		int prefixFaces = 0;
		int totalFaces = sorted.Sum(item => item.Faces);
		int bestIndex = 0;
		double bestScore = double.MaxValue;
		for (int i = 1; i < sorted.Length; i++)
		{
			prefixFaces += sorted[i - 1].Faces;

			// Balance the halves by their worse occupancy; 1.0 is exactly at budget.
			double lowerScore = (MapTilePlan.ShellFaceDefinitions + prefixFaces) / (double)faceBudget;
			double upperScore = (MapTilePlan.ShellFaceDefinitions + totalFaces - prefixFaces) / (double)faceBudget;
			double score = Math.Max(lowerScore, upperScore);
			if (score < bestScore)
			{
				bestScore = score;
				bestIndex = i;
			}
		}

		if (bestIndex <= 0)
			return false;

		double boundary = (Coordinate(sorted[bestIndex - 1], axis) + Coordinate(sorted[bestIndex], axis)) * 0.5;
		if (!IsInterior(bounds, axis, boundary))
			return false;

		lower = SliceLower(bounds, axis, boundary);
		upper = SliceUpper(bounds, axis, boundary);
		lowerBuildings = sorted.Take(bestIndex).ToArray();
		upperBuildings = sorted.Skip(bestIndex).ToArray();
		return lowerBuildings.Count > 0 && upperBuildings.Count > 0;
	}

	private static double Coordinate(BuildingCost cost, SplitAxis axis)
		=> axis == SplitAxis.Latitude ? cost.Lat : cost.Lon;

	private static bool IsInterior(GeoBounds bounds, SplitAxis axis, double value)
		=> axis == SplitAxis.Latitude
			? value > bounds.MinLat && value < bounds.MaxLat
			: value > bounds.MinLon && value < bounds.MaxLon;

	private static GeoBounds SliceLower(GeoBounds bounds, SplitAxis axis, double boundary)
		=> axis == SplitAxis.Latitude ? bounds with { MaxLat = boundary } : bounds with { MaxLon = boundary };

	private static GeoBounds SliceUpper(GeoBounds bounds, SplitAxis axis, double boundary)
		=> axis == SplitAxis.Latitude ? bounds with { MinLat = boundary } : bounds with { MinLon = boundary };
}
