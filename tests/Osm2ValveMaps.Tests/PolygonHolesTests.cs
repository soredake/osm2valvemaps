using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class PolygonHolesTests
{
	[Fact]
	public void Cut_RemovesTheCourtyardAreaFromTheFootprint()
	{
		// A 10 m square block with a 4 m square courtyard in the middle.
		var outer = new Polygon(new[]
		{
			new Vec3(0, 0, 0),
			new Vec3(10, 0, 0),
			new Vec3(10, 0, 10),
			new Vec3(0, 0, 10)
		});
		var hole = new Polygon(new[]
		{
			new Vec3(3, 0, 3),
			new Vec3(7, 0, 3),
			new Vec3(7, 0, 7),
			new Vec3(3, 0, 7)
		});

		Polygon? cut = PolygonHoles.Cut(outer, new[] { hole });
		Assert.NotNull(cut);

		List<Polygon> parts = ConvexPartitioner.Partition(cut!);
		Assert.NotEmpty(parts);

		double area = parts.Sum(p => p.SignedArea());
		Assert.Equal(100 - 16, area, 3);

		// No part may contain the courtyard centre.
		var centre = new Vec3(5, 0, 5);
		Assert.DoesNotContain(parts, part => ContainsPoint(part, centre));
	}

	[Fact]
	public void Cut_KeepsTheFootprintWhenTheHoleIsOutside()
	{
		var outer = new Polygon(new[]
		{
			new Vec3(0, 0, 0),
			new Vec3(10, 0, 0),
			new Vec3(10, 0, 10),
			new Vec3(0, 0, 10)
		});
		var away = new Polygon(new[]
		{
			new Vec3(30, 0, 30),
			new Vec3(34, 0, 30),
			new Vec3(34, 0, 34),
			new Vec3(30, 0, 34)
		});

		Polygon? cut = PolygonHoles.Cut(outer, new[] { away });
		Assert.NotNull(cut);
		Assert.Equal(100, cut!.SignedArea(), 3);
	}

	[Fact]
	public void Cut_LeavesAHoleFreeFootprintUnchanged()
	{
		var outer = new Polygon(new[]
		{
			new Vec3(0, 0, 0),
			new Vec3(10, 0, 0),
			new Vec3(10, 0, 10),
			new Vec3(0, 0, 10)
		});

		Polygon? cut = PolygonHoles.Cut(outer, Array.Empty<Polygon>());
		Assert.NotNull(cut);
		Assert.Equal(4, cut!.Count);
	}

	private static bool ContainsPoint(Polygon polygon, Vec3 point)
	{
		bool inside = false;
		for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
		{
			Vec3 a = polygon.At(i);
			Vec3 b = polygon.At(j);
			if ((a.Z > point.Z) != (b.Z > point.Z)
				&& point.X < ((b.X - a.X) * (point.Z - a.Z) / (b.Z - a.Z)) + a.X)
				inside = !inside;
		}
		return inside;
	}
}
