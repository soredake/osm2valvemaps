namespace Osm2ValveMaps.Core;

/// <summary>A point where two surface roads cross or meet.</summary>
public readonly record struct RoadJunction(double X, double Z, double RadiusMeters, int RoadAId, int RoadBId);

/// <summary>
/// Finds intersections between surface road centerlines so exporters can place a junction
/// pad over the seam instead of letting two carriageway ribbons overlap.
/// </summary>
public static class RoadJunctions
{
	/// <summary>Roads whose endpoints are closer than this (metres) count as sharing a node, not crossing.</summary>
	public const double EndpointToleranceMeters = 0.5;

	/// <summary>Intersections closer than this (metres) are merged into one junction.</summary>
	public const double MergeToleranceMeters = 2.0;

	public static IReadOnlyList<RoadJunction> Find(IReadOnlyList<PlacedRoad> roads)
	{
		ArgumentNullException.ThrowIfNull(roads);

		var result = new List<RoadJunction>();
		for (int i = 0; i < roads.Count; i++)
		{
			PlacedRoad a = roads[i];
			if (a.IsTunnel)
				continue;
			for (int j = i + 1; j < roads.Count; j++)
			{
				PlacedRoad b = roads[j];
				if (b.IsTunnel)
					continue;

				for (int ea = 0; ea + 1 < a.Centerline.Length; ea++)
				{
					for (int eb = 0; eb + 1 < b.Centerline.Length; eb++)
					{
						Vec3 p1 = a.Centerline[ea], p2 = a.Centerline[ea + 1];
						Vec3 q1 = b.Centerline[eb], q2 = b.Centerline[eb + 1];
						if (!TryIntersect(p1, p2, q1, q2, out double x, out double z))
							continue;
						if (IsSharedEndpoint(p1, p2, q1, q2, x, z))
							continue;

						double radius = Math.Max(a.Width, b.Width) * 0.5 + 1.0;
						bool merged = false;
						for (int k = 0; k < result.Count; k++)
						{
							RoadJunction existing = result[k];
							double dx = existing.X - x, dz = existing.Z - z;
							if (dx * dx + dz * dz <= MergeToleranceMeters * MergeToleranceMeters)
							{
								result[k] = existing with { RadiusMeters = Math.Max(existing.RadiusMeters, radius) };
								merged = true;
								break;
							}
						}
						if (!merged)
							result.Add(new RoadJunction(x, z, radius, (int)a.Source.Id, (int)b.Source.Id));
					}
				}
			}
		}
		return result;
	}

	private static bool TryIntersect(Vec3 a1, Vec3 a2, Vec3 b1, Vec3 b2, out double x, out double z)
	{
		x = 0;
		z = 0;
		double dax = a2.X - a1.X, daz = a2.Z - a1.Z;
		double dbx = b2.X - b1.X, dbz = b2.Z - b1.Z;
		double denominator = dax * dbz - daz * dbx;
		if (Math.Abs(denominator) < 1e-9)
			return false;

		double t = ((b1.X - a1.X) * dbz - (b1.Z - a1.Z) * dbx) / denominator;
		double u = ((b1.X - a1.X) * daz - (b1.Z - a1.Z) * dax) / denominator;
		const double eps = 1e-6;
		if (t < eps || t > 1 - eps || u < eps || u > 1 - eps)
			return false;

		x = a1.X + t * dax;
		z = a1.Z + t * daz;
		return true;
	}

	private static bool IsSharedEndpoint(Vec3 a1, Vec3 a2, Vec3 b1, Vec3 b2, double x, double z)
	{
		return Near(x, z, a1) || Near(x, z, a2) || Near(x, z, b1) || Near(x, z, b2);

		static bool Near(double x, double z, Vec3 p)
		{
			double dx = p.X - x, dz = p.Z - z;
			return dx * dx + dz * dz <= EndpointToleranceMeters * EndpointToleranceMeters;
		}
	}
}
