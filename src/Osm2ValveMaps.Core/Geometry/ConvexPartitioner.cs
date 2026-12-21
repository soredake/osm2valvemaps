namespace Osm2ValveMaps.Core;

/// <summary>
/// Decomposes a simple (possibly concave) counter-clockwise X/Z polygon into convex pieces.
/// Uses Mark Bayazit's recursive algorithm and falls back to ear clipping if it cannot
/// produce a valid convex partition for a degenerate input.
/// </summary>
public static class ConvexPartitioner
{
	public const double DefaultCollinearTolerance = 1e-6;
	private const int MaxRecursionDepth = 128;

	public static List<Polygon> Partition(Polygon polygon, double collinearTolerance = DefaultCollinearTolerance)
	{
		var result = new List<Polygon>();
		if (polygon.Count < 3)
			return result;

		Polygon start = polygon.EnsureCcw();
		Polygon? simplified = start.SimplifyCollinear(collinearTolerance);
		if (simplified is null)
			return result;
		start = simplified.EnsureCcw();

		var candidates = new List<Polygon>();
		bool ok = PartitionRecursive(start, candidates, 0, collinearTolerance);
		if (ok && candidates.Count > 0 && candidates.All(p => p.Count >= 3 && p.EnsureCcw().IsConvex()))
		{
			foreach (Polygon piece in candidates)
			{
				Polygon? cleaned = piece.EnsureCcw().SimplifyCollinear(collinearTolerance);
				if (cleaned is null)
				{
					ok = false;
					break;
				}
				result.Add(cleaned.EnsureCcw());
			}
			if (ok)
				return result;
		}

		// Degenerate or failed Bayazit split: triangles are always convex.
		return Triangulate(start, collinearTolerance);
	}

	private static bool PartitionRecursive(Polygon polygon, List<Polygon> output, int depth, double collinearTolerance)
	{
		if (depth > MaxRecursionDepth)
			return false;

		Polygon p = polygon.EnsureCcw();
		Polygon? simplified = p.SimplifyCollinear(collinearTolerance);
		if (simplified is null)
			return false;
		p = simplified.EnsureCcw();

		if (p.SignedArea() <= collinearTolerance)
			return false;

		for (int i = 0; i < p.Count; i++)
		{
			Vec3 prev = p.At(i - 1);
			Vec3 on = p.At(i);
			Vec3 next = p.At(i + 1);

			if (!Geometry2D.Reflex(prev, on, next))
				continue;

			double lowerDist = double.MaxValue;
			double upperDist = double.MaxValue;
			Vec3 lowerInt = Vec3.Zero;
			Vec3 upperInt = Vec3.Zero;
			int lowerIndex = 0;
			int upperIndex = 0;

			for (int j = 0; j < p.Count; j++)
			{
				if ((i == j) || (i == ((j + 1) % p.Count)) || (i == (j - 1 + p.Count) % p.Count))
					continue;

				Vec3 jSelf = p.At(j);
				Vec3 jPrev = p.At(j - 1);

				bool leftOK = Geometry2D.Area(prev, on, jSelf) > 0;
				bool rightOK = Geometry2D.Area(prev, on, jPrev) < 0;
				bool leftOnOK = Geometry2D.IsCollinear(prev, on, jSelf);
				bool rightOnOK = Geometry2D.IsCollinear(prev, on, jPrev);

				if (leftOnOK || rightOnOK)
				{
					double d = Vec3.SquaredDistanceXZ(on, jSelf);
					if (d < lowerDist)
					{
						lowerDist = d;
						lowerInt = jSelf;
						lowerIndex = j;
					}

					d = Vec3.SquaredDistanceXZ(on, jPrev);
					if (d < lowerDist)
					{
						lowerDist = d;
						lowerInt = jPrev;
						lowerIndex = j - 1;
					}
				}
				else if (leftOK && rightOK)
				{
					Vec3 intersect = Geometry2D.LineIntersect(p.At(i - 1), p.At(i), p.At(j), p.At(j - 1));
					if (Geometry2D.Area(p.At(i + 1), p.At(i), intersect) < 0)
					{
						double d = Vec3.SquaredDistanceXZ(p.At(i), intersect);
						if (d < lowerDist)
						{
							lowerDist = d;
							lowerInt = intersect;
							lowerIndex = j;
						}
					}
				}

				Vec3 jNext = p.At(j + 1);
				bool leftOKn = Geometry2D.Area(next, on, jNext) > 0;
				bool rightOKn = Geometry2D.Area(next, on, jSelf) < 0;
				bool leftOnOKn = Geometry2D.IsCollinear(next, on, jNext);
				bool rightOnOKn = Geometry2D.IsCollinear(next, on, jSelf);

				if (leftOnOKn || rightOnOKn)
				{
					double d = Vec3.SquaredDistanceXZ(on, jNext);
					if (d < upperDist)
					{
						upperDist = d;
						upperInt = jNext;
						upperIndex = j + 1;
					}

					d = Vec3.SquaredDistanceXZ(on, jSelf);
					if (d < upperDist)
					{
						upperDist = d;
						upperInt = jSelf;
						upperIndex = j;
					}
				}
				else if (leftOKn && rightOKn)
				{
					Vec3 intersect = Geometry2D.LineIntersect(p.At(i + 1), p.At(i), p.At(j), p.At(j + 1));
					if (Geometry2D.Area(p.At(i - 1), p.At(i), intersect) > 0)
					{
						double d = Vec3.SquaredDistanceXZ(p.At(i), intersect);
						if (d < upperDist)
						{
							upperDist = d;
							upperIndex = j;
							upperInt = intersect;
						}
					}
				}
			}

			if (lowerDist == double.MaxValue || upperDist == double.MaxValue)
				return false;

			Polygon lowerPoly;
			Polygon upperPoly;
			if (lowerIndex == (upperIndex + 1) % p.Count)
			{
				// The two intersections are adjacent: split through their midpoint.
				Vec3 sp = (lowerInt + upperInt) * 0.5;
				Polygon lower = p.Copy(i, upperIndex, 1);
				lower.Vertices[^1] = sp;
				Polygon upper = p.Copy(lowerIndex, i, 1);
				upper.Vertices[^1] = sp;
				lowerPoly = lower;
				upperPoly = upper;
			}
			else
			{
				double highest = 0;
				int bestIndex = lowerIndex;
				while (upperIndex < lowerIndex)
					upperIndex += p.Count;

				for (int j = lowerIndex; j <= upperIndex; ++j)
				{
					if (!CanSee(i, j, p))
						continue;

					double score = 1.0 / (Vec3.SquaredDistanceXZ(p.At(i), p.At(j)) + 1.0);
					Vec3 prevj = p.At(j - 1);
					Vec3 onj = p.At(j);
					Vec3 nextj = p.At(j + 1);

					if (Geometry2D.Reflex(prevj, onj, nextj))
					{
						if ((Geometry2D.Area(prevj, onj, on) <= 0) && (Geometry2D.Area(nextj, onj, on) >= 0))
							score += 3;
						else
							score += 2;
					}
					else
					{
						score += 1;
					}

					if (score > highest)
					{
						bestIndex = j;
						highest = score;
					}
				}

				int normalizedBest = ((bestIndex % p.Count) + p.Count) % p.Count;
				if (normalizedBest == i)
					return false;

				lowerPoly = p.Copy(i, bestIndex, 0);
				upperPoly = p.Copy(bestIndex, i, 0);
			}

			if (lowerPoly.Count < 3 || upperPoly.Count < 3)
				return false;

			if (lowerPoly.Count < upperPoly.Count)
			{
				if (!PartitionRecursive(lowerPoly, output, depth + 1, collinearTolerance))
					return false;
				return PartitionRecursive(upperPoly, output, depth + 1, collinearTolerance);
			}
			else
			{
				if (!PartitionRecursive(upperPoly, output, depth + 1, collinearTolerance))
					return false;
				return PartitionRecursive(lowerPoly, output, depth + 1, collinearTolerance);
			}
		}

		output.Add(p);
		return true;
	}

	private static bool CanSee(int i, int j, Polygon p)
	{
		Vec3 prev = p.At(i - 1);
		Vec3 on = p.At(i);
		Vec3 next = p.At(i + 1);

		Vec3 prevj = p.At(j - 1);
		Vec3 onj = p.At(j);
		Vec3 nextj = p.At(j + 1);

		if (Geometry2D.Reflex(prev, on, next))
		{
			if ((Geometry2D.Area(on, prev, onj) >= 0) && (Geometry2D.Area(on, next, onj) <= 0))
				return false;
		}
		else
		{
			if ((Geometry2D.Area(on, next, onj) <= 0) || (Geometry2D.Area(on, prev, onj) >= 0))
				return false;
		}

		if (Geometry2D.Reflex(prevj, onj, nextj))
		{
			if ((Geometry2D.Area(onj, prevj, on) >= 0) && (Geometry2D.Area(onj, nextj, on) <= 0))
				return false;
		}
		else
		{
			if ((Geometry2D.Area(onj, nextj, on) <= 0) || (Geometry2D.Area(onj, prevj, on) >= 0))
				return false;
		}

		Vec3 p1 = p.At(i);
		Vec3 p2 = p.At(j);
		for (int k = 0; k < p.Count; k++)
		{
			Vec3 q1 = p.At(k);
			Vec3 q2 = p.At(k + 1);
			if (p1 == q1 || p1 == q2 || p2 == q1 || p2 == q2)
				continue;

			if (Geometry2D.SegmentIntersect(p1, p2, q1, q2, out _))
				return false;
		}

		return true;
	}

	/// <summary>Ear-clipping triangulation used as a guaranteed-convex fallback.</summary>
	public static List<Polygon> Triangulate(Polygon polygon, double tolerance = DefaultCollinearTolerance)
	{
		var triangles = new List<Polygon>();
		Polygon start = polygon.EnsureCcw();
		Polygon? simplified = start.SimplifyCollinear(tolerance);
		if (simplified is null)
			return triangles;
		var points = new List<Vec3>(simplified.EnsureCcw().Vertices);
		if (points.Count < 3 || SimplifiedArea(points) <= tolerance)
			return triangles;

		int guard = 0;
		while (points.Count > 3 && guard++ < 10000)
		{
			bool clipped = false;
			for (int i = 0; i < points.Count; i++)
			{
				Vec3 a = points[(i - 1 + points.Count) % points.Count];
				Vec3 b = points[i];
				Vec3 c = points[(i + 1) % points.Count];
				if (Geometry2D.Area(a, b, c) <= tolerance)
					continue;

				bool contains = false;
				for (int j = 0; j < points.Count; j++)
				{
					if (j == i || j == (i - 1 + points.Count) % points.Count || j == (i + 1) % points.Count)
						continue;
					if (PointInTriangle(points[j], a, b, c, tolerance))
					{
						contains = true;
						break;
					}
				}

				if (contains)
					continue;

				triangles.Add(new Polygon(new[] { a, b, c }));
				points.RemoveAt(i);
				clipped = true;
				break;
			}

			if (!clipped)
			{
				// Remove a degenerate collinear vertex if one is blocking every ear.
				int redundant = -1;
				for (int i = 0; i < points.Count; i++)
				{
					if (Geometry2D.IsCollinear(points[(i - 1 + points.Count) % points.Count], points[i], points[(i + 1) % points.Count], tolerance))
					{
						redundant = i;
						break;
					}
				}
				if (redundant < 0)
					break;
				points.RemoveAt(redundant);
			}
		}

		if (points.Count == 3 && Geometry2D.Area(points[0], points[1], points[2]) > tolerance)
			triangles.Add(new Polygon(points.ToArray()));

		return triangles;
	}

	private static double SimplifiedArea(List<Vec3> points)
	{
		double area = 0;
		for (int i = 0; i < points.Count; i++)
		{
			Vec3 a = points[i];
			Vec3 b = points[(i + 1) % points.Count];
			area += a.X * b.Z - a.Z * b.X;
		}
		return area * 0.5;
	}

	private static bool PointInTriangle(Vec3 p, Vec3 a, Vec3 b, Vec3 c, double tolerance)
	{
		return Geometry2D.Area(a, b, p) >= -tolerance
			&& Geometry2D.Area(b, c, p) >= -tolerance
			&& Geometry2D.Area(c, a, p) >= -tolerance;
	}
}
