namespace Osm2ValveMaps.Core;

/// <summary>One output region produced by the budget-aware tiler.</summary>
public sealed record MapTile(
	string Name,
	int Index,
	GeoBounds Bounds,
	int BuildingCount,
	int EstimatedFaceDefinitions,
	bool ExceedsBudget);

/// <summary>A deterministic guillotine partition of the requested region into compile-sized tiles.</summary>
public sealed record MapTilePlan(
	GeoBounds Region,
	int FaceBudget,
	IReadOnlyList<MapTile> Tiles)
{
	public const int ShellFaceDefinitions = 36; // Six boxes, six faces each.
	public IEnumerable<MapTile> OverBudgetTiles => Tiles.Where(tile => tile.ExceedsBudget);
}

/// <summary>
/// Splits a geographic region at building-centroid boundaries until every tile's estimated face
/// count fits the budget. The estimate includes the six shell boxes and is deliberately based on
/// pre-snap convex parts, so it is an upper bound for the MAP exporter.
/// </summary>
public static class TilePlanner
{
	private const int MaximumDepth = 64;

	private sealed record BuildingCost(double Lat, double Lon, int Faces);

	public static MapTilePlan Plan(OsmMap map, MapOptions options, int faceBudget)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentNullException.ThrowIfNull(options);
		if (faceBudget <= MapTilePlan.ShellFaceDefinitions)
			throw new ArgumentOutOfRangeException(nameof(faceBudget), $"Face budget must exceed the shell overhead of {MapTilePlan.ShellFaceDefinitions} faces.");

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
		Split(region, costs, leaves, 0, faceBudget);

		var ordered = leaves
			.OrderBy(leaf => leaf.Bounds.CenterLat)
			.ThenBy(leaf => leaf.Bounds.CenterLon)
			.ToArray();

		var tiles = new MapTile[ordered.Length];
		for (int i = 0; i < ordered.Length; i++)
		{
			(GeoBounds bounds, IReadOnlyList<BuildingCost> buildings) = ordered[i];
			int faces = MapTilePlan.ShellFaceDefinitions + buildings.Sum(item => item.Faces);
			string name = $"tile_{i + 1:000}";
			tiles[i] = new MapTile(name, i + 1, bounds, buildings.Count, faces, faces > faceBudget);
		}

		return new MapTilePlan(region, faceBudget, tiles);
	}

	private static void Split(
		GeoBounds bounds,
		IReadOnlyList<BuildingCost> buildings,
		List<(GeoBounds Bounds, IReadOnlyList<BuildingCost> Buildings)> leaves,
		int depth,
		int faceBudget)
	{
		int faces = MapTilePlan.ShellFaceDefinitions + buildings.Sum(item => item.Faces);
		if (faces <= faceBudget || buildings.Count <= 1 || depth >= MaximumDepth)
		{
			leaves.Add((bounds, buildings));
			return;
		}

		SplitAxis axis = ChooseAxis(bounds);
		if (!TrySplitByAxis(bounds, buildings, axis, out GeoBounds lower, out GeoBounds upper,
			out IReadOnlyList<BuildingCost> lowerBuildings, out IReadOnlyList<BuildingCost> upperBuildings))
		{
			axis = axis == SplitAxis.Latitude ? SplitAxis.Longitude : SplitAxis.Latitude;
			if (!TrySplitByAxis(bounds, buildings, axis, out lower, out upper, out lowerBuildings, out upperBuildings))
			{
				leaves.Add((bounds, buildings));
				return;
			}
		}

		Split(lower, lowerBuildings, leaves, depth + 1, faceBudget);
		Split(upper, upperBuildings, leaves, depth + 1, faceBudget);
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
		int bestBalance = int.MaxValue;
		for (int i = 1; i < sorted.Length; i++)
		{
			prefixFaces += sorted[i - 1].Faces;
			int lowerFaces = MapTilePlan.ShellFaceDefinitions + prefixFaces;
			int upperFaces = MapTilePlan.ShellFaceDefinitions + totalFaces - prefixFaces;
			int balance = Math.Max(lowerFaces, upperFaces);
			if (balance < bestBalance)
			{
				bestBalance = balance;
				bestIndex = i;
			}
		}

		if (bestIndex <= 0)
			return false;

		double lowerCoordinate = axis == SplitAxis.Latitude ? sorted[bestIndex - 1].Lat : sorted[bestIndex - 1].Lon;
		double upperCoordinate = axis == SplitAxis.Latitude ? sorted[bestIndex].Lat : sorted[bestIndex].Lon;
		double boundary = (lowerCoordinate + upperCoordinate) * 0.5;
		if (axis == SplitAxis.Latitude)
		{
			if (boundary <= bounds.MinLat || boundary >= bounds.MaxLat)
				return false;
			lower = bounds with { MaxLat = boundary };
			upper = bounds with { MinLat = boundary };
		}
		else
		{
			if (boundary <= bounds.MinLon || boundary >= bounds.MaxLon)
				return false;
			lower = bounds with { MaxLon = boundary };
			upper = bounds with { MinLon = boundary };
		}

		lowerBuildings = sorted.Take(bestIndex).ToArray();
		upperBuildings = sorted.Skip(bestIndex).ToArray();
		return lowerBuildings.Count > 0 && upperBuildings.Count > 0;
	}
}
