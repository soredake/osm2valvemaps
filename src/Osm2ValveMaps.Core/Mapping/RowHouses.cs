namespace Osm2ValveMaps.Core;

/// <summary>Pair of buildings whose footprints touch along a shared (party) wall.</summary>
public readonly record struct SharedWallPair(int BuildingAIndex, int BuildingBIndex);

/// <summary>
/// Detects terrace/row-house neighbours whose footprints meet edge-to-edge, mirroring
/// Arnis' party-wall handling: attached houses keep a common party wall instead of a gap.
/// </summary>
public static class RowHouses
{
	/// <summary>Two footprints closer than this (metres) along an edge count as sharing a wall.</summary>
	public const double WallToleranceMeters = 0.35;

	/// <summary>Returns index pairs of buildings whose boundaries touch within <see cref="WallToleranceMeters"/>.</summary>
	public static IReadOnlyList<SharedWallPair> FindSharedWalls(IReadOnlyList<PlacedBuilding> buildings)
	{
		ArgumentNullException.ThrowIfNull(buildings);

		var result = new List<SharedWallPair>();
		for (int i = 0; i < buildings.Count; i++)
		{
			Polygon a = buildings[i].Footprint;
			for (int j = i + 1; j < buildings.Count; j++)
			{
				Polygon b = buildings[j].Footprint;
				if (EdgesTouch(a, b))
					result.Add(new SharedWallPair(i, j));
			}
		}
		return result;
	}

	private static bool EdgesTouch(Polygon a, Polygon b)
	{
		double toleranceSquared = WallToleranceMeters * WallToleranceMeters;
		for (int i = 0; i < a.Count; i++)
		{
			Vec3 a1 = a.At(i), a2 = a.At((i + 1) % a.Count);
			for (int j = 0; j < b.Count; j++)
			{
				Vec3 b1 = b.At(j), b2 = b.At((j + 1) % b.Count);
				// Exclude crossings/overlaps of large interiors: only near-parallel shared edges count.
				if (SegmentDistanceSquared(a1, a2, b1, b2) <= toleranceSquared)
					return true;
			}
		}
		return false;
	}

	private static double SegmentDistanceSquared(Vec3 a1, Vec3 a2, Vec3 b1, Vec3 b2)
	{
		double min = Math.Min(
			Math.Min(PointSegmentDistanceSquared(a1, b1, b2), PointSegmentDistanceSquared(a2, b1, b2)),
			Math.Min(PointSegmentDistanceSquared(b1, a1, a2), PointSegmentDistanceSquared(b2, a1, a2)));
		return min;
	}

	private static double PointSegmentDistanceSquared(Vec3 p, Vec3 a, Vec3 b)
	{
		double dx = b.X - a.X, dz = b.Z - a.Z;
		double lengthSquared = dx * dx + dz * dz;
		if (lengthSquared < 1e-12)
			return Sq(p.X - a.X) + Sq(p.Z - a.Z);
		double t = Math.Clamp(((p.X - a.X) * dx + (p.Z - a.Z) * dz) / lengthSquared, 0, 1);
		double x = a.X + t * dx, z = a.Z + t * dz;
		return Sq(p.X - x) + Sq(p.Z - z);

		static double Sq(double v) => v * v;
	}
}
