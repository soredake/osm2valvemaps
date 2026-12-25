namespace Osm2ValveMaps.Core;

/// <summary>
/// Cuts inner rings (courtyards, holes) out of an outer ring by attaching each hole to the
/// outer boundary with a zero-width bridge. The result is one simple ring that a convex
/// partitioner splits into the real footprint: a block with a courtyard no longer becomes a
/// solid box, so the volume and the faces inside the courtyard disappear.
/// </summary>
public static class PolygonHoles
{
	/// <summary>
	/// Joins <paramref name="outer"/> with every ring in <paramref name="holes"/>.
	/// Holes that do not lie inside the outer ring are ignored, and a ring that no hole sits
	/// in is returned unchanged. Returns <c>null</c> when the outer ring is degenerate.
	/// </summary>
	public static Polygon? Cut(Polygon outer, IReadOnlyList<Polygon> holes)
	{
		ArgumentNullException.ThrowIfNull(outer);
		ArgumentNullException.ThrowIfNull(holes);

		Polygon current = outer.EnsureCcw();
		if (current.Count < 3)
			return null;

		foreach (Polygon hole in holes)
		{
			if (hole.Count < 3)
				continue;

			Polygon ring = hole.EnsureCcw().Reversed();
			Vec3 anchor = ring.At(0);
			if (!Contains(current, anchor))
				continue;

			current = Bridge(current, ring, anchor) ?? current;
		}

		return current;
	}

	/// <summary>
	/// Splices <paramref name="ring"/> into <paramref name="outer"/> at <paramref name="holeStart"/>
	/// using the nearest outer vertex as the bridge point. The outer ring keeps its winding; the
	/// hole is walked in the opposite direction, so the filled area is outer minus hole.
	/// </summary>
	private static Polygon? Bridge(Polygon outer, Polygon ring, Vec3 holeStart)
	{
		int outerIndex = 0;
		double best = double.MaxValue;
		for (int i = 0; i < outer.Count; i++)
		{
			double distance = Vec3.SquaredDistanceXZ(outer.At(i), holeStart);
			if (distance < best)
			{
				best = distance;
				outerIndex = i;
			}
		}

		int ringIndex = 0;
		best = double.MaxValue;
		for (int i = 0; i < ring.Count; i++)
		{
			double distance = Vec3.SquaredDistanceXZ(ring.At(i), holeStart);
			if (distance < best)
			{
				best = distance;
				ringIndex = i;
			}
		}

		// Bridge vertices are duplicated so the two sides of the zero-width seam stay separate
		// and the ring remains explicitly closed when the partitioner walks it.
		var vertices = new List<Vec3>(outer.Count + ring.Count + 2);
		for (int i = 0; i <= outerIndex; i++)
			vertices.Add(outer.At(i));

		for (int i = 0; i < ring.Count; i++)
			vertices.Add(ring.At(ringIndex + i));

		// Seam back to the outer ring: a single copy each side is enough, but the walk must be
		// hole ring -> bridge back to outer -> continue the outer ring from after the bridge.
		vertices.Add(ring.At(ringIndex));
		vertices.Add(outer.At(outerIndex));

		for (int i = outerIndex + 1; i < outer.Count; i++)
			vertices.Add(outer.At(i));

		return new Polygon(vertices.ToArray());
	}

	/// <summary>Even-odd point-in-polygon test in the X/Z plane, boundary counts as inside.</summary>
	private static bool Contains(Polygon polygon, Vec3 point)
	{
		bool inside = false;
		for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
		{
			Vec3 a = polygon.At(i);
			Vec3 b = polygon.At(j);
			bool straddles = (a.Z > point.Z) != (b.Z > point.Z);
			if (straddles && point.X < ((b.X - a.X) * (point.Z - a.Z) / (b.Z - a.Z)) + a.X)
				inside = !inside;
		}

		return inside;
	}
}
