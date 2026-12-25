using System.Globalization;
using System.Xml.Linq;

namespace Osm2ValveMaps.Core;

/// <summary>A flat (X/Z) polygon with counter-clockwise vertices.</summary>
public sealed class Polygon
{
	public Vec3[] Vertices { get; }

	public Polygon(Vec3[] vertices)
	{
		Vertices = vertices ?? throw new ArgumentNullException(nameof(vertices));
	}

	public int Count => Vertices.Length;

	public Vec3 At(int index) => Vertices[((index % Vertices.Length) + Vertices.Length) % Vertices.Length];

	/// <summary>Returns the slice from <paramref name="start"/> to <paramref name="end"/> inclusive, wrapping around, plus <paramref name="extra"/> placeholder vertices.</summary>
	public Polygon Copy(int start, int end, int extra)
	{
		while (end < start)
			end += Vertices.Length;

		var result = new Vec3[end - start + 1 + extra];
		for (int k = 0; start <= end; start++, k++)
			result[k] = At(start);
		return new Polygon(result);
	}

	/// <summary>Removes collinear vertices. Returns null if fewer than three vertices remain.</summary>
	public Polygon? SimplifyCollinear(double tolerance)
	{
		if (Vertices.Length < 3)
			return null;

		var kept = new List<Vec3>(Vertices.Length);
		for (int i = 0; i < Vertices.Length; i++)
		{
			Vec3 prev = At(i - 1);
			Vec3 current = At(i);
			Vec3 next = At(i + 1);
			if (Math.Abs(Geometry2D.Area(prev, current, next)) <= tolerance)
				continue;
			kept.Add(current);
		}

		return kept.Count >= 3 ? new Polygon(kept.ToArray()) : null;
	}

	public Polygon EnsureCcw()
	{
		return SignedArea() >= 0 ? this : Reversed();
	}

	/// <summary>Same ring, traversed clockwise: holes run opposite to the outer boundary.</summary>
	public Polygon Reversed()
	{
		var reversed = new Vec3[Vertices.Length];
		for (int i = 0; i < Vertices.Length; i++)
			reversed[i] = Vertices[Vertices.Length - 1 - i];
		return new Polygon(reversed);
	}

	public double SignedArea()
	{
		double area = 0;
		for (int i = 0; i < Vertices.Length; i++)
		{
			Vec3 a = Vertices[i];
			Vec3 b = Vertices[(i + 1) % Vertices.Length];
			area += a.X * b.Z - a.Z * b.X;
		}
		return area * 0.5;
	}

	/// <summary>True when every turn is left (or collinear) for a counter-clockwise polygon.</summary>
	public bool IsConvex(double tolerance = 1e-7)
	{
		if (Vertices.Length < 3 || SignedArea() <= tolerance)
			return false;

		for (int i = 0; i < Vertices.Length; i++)
		{
			if (Geometry2D.Area(At(i - 1), At(i), At(i + 1)) < -tolerance)
				return false;
		}
		return true;
	}

	/// <summary>Returns the centroid (center of mass) of the polygon projected on X/Z plane.</summary>
	public Vec3 Centroid()
	{
		if (Vertices.Length == 0)
			return Vec3.Zero;
		if (Vertices.Length == 1)
			return new Vec3(Vertices[0].X, 0, Vertices[0].Z);
		if (Vertices.Length == 2)
			return new Vec3((Vertices[0].X + Vertices[1].X) * 0.5, 0, (Vertices[0].Z + Vertices[1].Z) * 0.5);

		double area = 0;
		double cx = 0;
		double cz = 0;

		for (int i = 0; i < Vertices.Length; i++)
		{
			Vec3 a = Vertices[i];
			Vec3 b = Vertices[(i + 1) % Vertices.Length];
			double cross = a.X * b.Z - b.X * a.Z;
			area += cross;
			cx += (a.X + b.X) * cross;
			cz += (a.Z + b.Z) * cross;
		}

		area *= 0.5;
		if (Math.Abs(area) < 1e-10)
		{
			// Degenerate - return average
			cx = 0;
			cz = 0;
			foreach (Vec3 v in Vertices)
			{
				cx += v.X;
				cz += v.Z;
			}
			return new Vec3(cx / Vertices.Length, 0, cz / Vertices.Length);
		}

		cx /= (6 * area);
		cz /= (6 * area);
		return new Vec3(cx, 0, cz);
	}
}

/// <summary>Flat X/Z geometry helpers used by the convex partitioner.</summary>
public static class Geometry2D
{
	/// <summary>Twice the signed area of triangle (a, b, c) projected on X/Z. Positive for counter-clockwise turns.</summary>
	public static double Area(Vec3 a, Vec3 b, Vec3 c)
	{
		return a.X * (b.Z - c.Z) + b.X * (c.Z - a.Z) + c.X * (a.Z - b.Z);
	}

	public static bool IsCollinear(Vec3 a, Vec3 b, Vec3 c, double tolerance = 1e-6)
	{
		return Math.Abs(Area(a, b, c)) <= tolerance;
	}

	public static bool Reflex(Vec3 prev, Vec3 on, Vec3 next)
	{
		if (IsCollinear(prev, on, next))
			return false;
		return Area(prev, on, next) < 0;
	}

	/// <summary>Intersection of two infinite lines through p1-p2 and q1-q2. Returns (0,0,0) when parallel.</summary>
	public static Vec3 LineIntersect(Vec3 p1, Vec3 p2, Vec3 q1, Vec3 q2)
	{
		double a1 = p2.Z - p1.Z;
		double b1 = p1.X - p2.X;
		double c1 = a1 * p1.X + b1 * p1.Z;
		double a2 = q2.Z - q1.Z;
		double b2 = q1.X - q2.X;
		double c2 = a2 * q1.X + b2 * q1.Z;
		double det = a1 * b2 - a2 * b1;

		if (Math.Abs(det) <= 1e-9)
			return Vec3.Zero;

		return new Vec3((b2 * c1 - b1 * c2) / det, 0, (a1 * c2 - a2 * c1) / det);
	}

	/// <summary>Tests whether two closed X/Z segments intersect and returns the intersection point.</summary>
	public static bool SegmentIntersect(Vec3 point1, Vec3 point2, Vec3 point3, Vec3 point4, out Vec3 point)
	{
		point = Vec3.Zero;

		double a = point4.Z - point3.Z;
		double b = point2.X - point1.X;
		double c = point4.X - point3.X;
		double d = point2.Z - point1.Z;
		double denom = a * b - c * d;

		if (Math.Abs(denom) <= 1e-9)
			return false;

		double e = point1.Z - point3.Z;
		double f = point1.X - point3.X;
		double inv = 1.0 / denom;
		double ua = (c * e - a * f) * inv;
		double ub = (b * e - d * f) * inv;

		if (ua < 0 || ua > 1 || ub < 0 || ub > 1)
			return false;

		point = new Vec3(point1.X + ua * b, 0, point1.Z + ua * d);
		return true;
	}

	public static Vec3 RotateXZ(Vec3 point, double radians)
	{
		double cos = Math.Cos(radians);
		double sin = Math.Sin(radians);
		return new Vec3(point.X * cos - point.Z * sin, point.Y, point.X * sin + point.Z * cos);
	}
}
