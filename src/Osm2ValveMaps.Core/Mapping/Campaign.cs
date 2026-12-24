namespace Osm2ValveMaps.Core;

/// <summary>A two-way level transition on the shared edge between two adjacent tiles.</summary>
public sealed record CampaignGate(
	string LandmarkName,
	string TargetMap,
	Vec3 TriggerMin,
	Vec3 TriggerMax,
	Vec3 LandmarkOrigin);

/// <summary>
/// Builds paired trigger_changelevel and info_landmark entities for adjacent tiles. Campaign mode is
/// limited to unrotated GoldSrc maps because the trigger volumes are axis-aligned brushes.
/// </summary>
public static class CampaignPlanner
{
	public const double TriggerDepth = 32.0;
	public const double TriggerWidth = 96.0;
	public const double TriggerHeight = 128.0;
	public const double LandmarkClearance = 96.0;
	private const double EdgeTolerance = 1e-9;

	public static IReadOnlyDictionary<string, IReadOnlyList<CampaignGate>> Plan(
		OsmMap map,
		MapTilePlan tilePlan,
		MapOptions options,
		string mapNamePrefix = "")
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentNullException.ThrowIfNull(tilePlan);
		ArgumentNullException.ThrowIfNull(options);
		if (Math.Abs(options.RotationDegrees) > 1e-9)
			throw new ArgumentException("Campaign linking requires --rotation 0 because trigger brushes are axis-aligned.", nameof(options));

		var shells = new Dictionary<string, ShellGeometry>();
		var layouts = new Dictionary<string, MapLayout>();
		foreach (MapTile tile in tilePlan.Tiles)
		{
			MapOptions tileOptions = options.WithBounds(tile.Bounds);
			MapProjection projection = new(tile.Bounds.CenterLat, tile.Bounds.CenterLon, options.RotationDegrees);
			MapLayout layout = MapLayout.Build(map, projection, tile.Bounds, options.ImportRoads, options.ImportVegetation, options.Layers);
			layouts[tile.Name] = layout;
			shells[tile.Name] = ShellGeometry.Compute(layout, tileOptions, options.TargetProfile, $".map ({options.TargetProfile.Name})");
		}

		var gatesByTile = tilePlan.Tiles.ToDictionary(tile => tile.Name, _ => new List<CampaignGate>());
		for (int firstIndex = 0; firstIndex < tilePlan.Tiles.Count; firstIndex++)
		{
			for (int secondIndex = firstIndex + 1; secondIndex < tilePlan.Tiles.Count; secondIndex++)
			{
				MapTile first = tilePlan.Tiles[firstIndex];
				MapTile second = tilePlan.Tiles[secondIndex];
				if (TryGetSharedSide(first.Bounds, second.Bounds, out Side firstSide, out Side secondSide, out double overlapMin, out double overlapMax)
					&& overlapMax > overlapMin + EdgeTolerance)
				{
					string landmark = $"gate_{first.Index:000}_{second.Index:000}";
					AddGate(first, firstSide, MapName(mapNamePrefix, second.Name), landmark, overlapMin, overlapMax, shells[first.Name], options, gatesByTile[first.Name]);
					AddGate(second, secondSide, MapName(mapNamePrefix, first.Name), landmark, overlapMin, overlapMax, shells[second.Name], options, gatesByTile[second.Name]);
				}
			}
		}

		return gatesByTile.ToDictionary(pair => pair.Key, pair => (IReadOnlyList<CampaignGate>)pair.Value);
	}

	private enum Side
	{
		West,
		East,
		South,
		North
	}

	private static bool TryGetSharedSide(
		GeoBounds first,
		GeoBounds second,
		out Side firstSide,
		out Side secondSide,
		out double overlapMin,
		out double overlapMax)
	{
		firstSide = default;
		secondSide = default;
		overlapMin = 0;
		overlapMax = 0;

		if (Close(first.MaxLon, second.MinLon))
		{
			firstSide = Side.East;
			secondSide = Side.West;
			overlapMin = Math.Max(first.MinLat, second.MinLat);
			overlapMax = Math.Min(first.MaxLat, second.MaxLat);
			return true;
		}

		if (Close(second.MaxLon, first.MinLon))
		{
			firstSide = Side.West;
			secondSide = Side.East;
			overlapMin = Math.Max(first.MinLat, second.MinLat);
			overlapMax = Math.Min(first.MaxLat, second.MaxLat);
			return true;
		}

		if (Close(first.MaxLat, second.MinLat))
		{
			firstSide = Side.North;
			secondSide = Side.South;
			overlapMin = Math.Max(first.MinLon, second.MinLon);
			overlapMax = Math.Min(first.MaxLon, second.MaxLon);
			return true;
		}

		if (Close(second.MaxLat, first.MinLat))
		{
			firstSide = Side.South;
			secondSide = Side.North;
			overlapMin = Math.Max(first.MinLon, second.MinLon);
			overlapMax = Math.Min(first.MaxLon, second.MaxLon);
			return true;
		}

		return false;
	}

	private static string MapName(string prefix, string tileName) =>
		string.IsNullOrEmpty(prefix) ? tileName : $"{prefix}_{tileName}";

	private static void AddGate(
		MapTile tile,
		Side side,
		string targetMap,
		string landmarkName,
		double overlapMin,
		double overlapMax,
		ShellGeometry shell,
		MapOptions options,
		List<CampaignGate> gates)
	{
		double unitsPerMeter = options.UnitsPerMeter;
		double midpoint = (overlapMin + overlapMax) * 0.5;
		var projection = new MapProjection(tile.Bounds.CenterLat, tile.Bounds.CenterLon, 0);
		double tangent;
		if (side is Side.West or Side.East)
		{
			Vec3 point = projection.Project(tile.Bounds.CenterLon, midpoint);
			tangent = -point.Z * unitsPerMeter;
		}
		else
		{
			Vec3 point = projection.Project(midpoint, tile.Bounds.CenterLat);
			tangent = point.X * unitsPerMeter;
		}

		double minX, maxX, minY, maxY;
		if (side is Side.West or Side.East)
		{
			tangent = Clamp(tangent, shell.InnerMin.Y + TriggerWidth / 2, shell.InnerMax.Y - TriggerWidth / 2);
			minX = side == Side.East
				? shell.InnerMax.X - TriggerDepth
				: shell.InnerMin.X;
			maxX = minX + TriggerDepth;
			minY = tangent - TriggerWidth / 2;
			maxY = tangent + TriggerWidth / 2;
		}
		else
		{
			tangent = Clamp(tangent, shell.InnerMin.X + TriggerWidth / 2, shell.InnerMax.X - TriggerWidth / 2);
			minX = tangent - TriggerWidth / 2;
			maxX = tangent + TriggerWidth / 2;
			minY = side == Side.South
				? shell.InnerMin.Y
				: shell.InnerMax.Y - TriggerDepth;
			maxY = minY + TriggerDepth;
		}

		Vec3 triggerMin = new(minX, minY, 0);
		Vec3 triggerMax = new(maxX, maxY, TriggerHeight);
		double landmarkX = (minX + maxX) * 0.5;
		double landmarkY = (minY + maxY) * 0.5;
		if (side == Side.East)
			landmarkX = shell.InnerMax.X - TriggerDepth - LandmarkClearance;
		else if (side == Side.West)
			landmarkX = shell.InnerMin.X + TriggerDepth + LandmarkClearance;
		else if (side == Side.South)
			landmarkY = shell.InnerMin.Y + TriggerDepth + LandmarkClearance;
		else
			landmarkY = shell.InnerMax.Y - TriggerDepth - LandmarkClearance;

		gates.Add(new CampaignGate(landmarkName, targetMap, triggerMin, triggerMax, new Vec3(landmarkX, landmarkY, 36)));
	}

	private static bool Close(double first, double second) => Math.Abs(first - second) <= EdgeTolerance;

	private static double Clamp(double value, double minimum, double maximum)
	{
		if (maximum < minimum)
			return (minimum + maximum) * 0.5;
		return Math.Min(Math.Max(value, minimum), maximum);
	}
}
