using Osm2ValveMaps.Core;
using Osm2ValveMaps.Cli;

namespace Osm2ValveMaps.Tests;

public class GeometryTests
{
	[Fact]
	public void Vec3_Format_UsesInvariantDecimalsAndNormalisesZero()
	{
		Assert.Equal("12.5", Vec3.Format(12.5));
		Assert.Equal("0", Vec3.Format(-0.0));
		Assert.Equal("0", Vec3.Format(-1e-9));
		Assert.Equal("1.234568", Vec3.Format(1.2345678));
	}

	[Fact]
	public void Vec3_Normalized_HandlesZeroVector()
	{
		Assert.Equal(Vec3.Zero, Vec3.Zero.Normalized());
		Vec3 normalized = new Vec3(3, 0, 4).Normalized();
		Assert.Equal(0.6, normalized.X, 9);
		Assert.Equal(0.8, normalized.Z, 9);
		Assert.Equal(1.0, normalized.Length, 9);
	}

	[Fact]
	public void Polygon_EnsureCcw_ReversesClockwiseRing()
	{
		var clockwise = new Polygon(new[]
		{
			new Vec3(0, 0, 0),
			new Vec3(0, 0, 10),
			new Vec3(10, 0, 10),
			new Vec3(10, 0, 0)
		});

		Assert.True(clockwise.SignedArea() < 0);
		Polygon ccw = clockwise.EnsureCcw();
		Assert.True(ccw.SignedArea() > 0);
		Assert.Equal(100.0, ccw.SignedArea(), 9);
		Assert.True(ccw.IsConvex());
	}

	[Fact]
	public void Polygon_SimplifyCollinear_RemovesMiddleVertex()
	{
		var withMidpoint = new Polygon(new[]
		{
			new Vec3(0, 0, 0),
			new Vec3(5, 0, 0),
			new Vec3(10, 0, 0),
			new Vec3(10, 0, 10),
			new Vec3(0, 0, 10)
		});

		Polygon? simplified = withMidpoint.SimplifyCollinear(1e-6);

		Assert.NotNull(simplified);
		Assert.Equal(4, simplified!.Count);
		Assert.Equal(100.0, simplified.SignedArea(), 9);
	}

	[Fact]
	public void Polygon_SimplifyCollinear_ReturnsNullForDegenerateRing()
	{
		var line = new Polygon(new[]
		{
			new Vec3(0, 0, 0),
			new Vec3(5, 0, 0),
			new Vec3(10, 0, 0)
		});

		Assert.Null(line.SimplifyCollinear(1e-6));
	}

	[Fact]
	public void SegmentIntersect_DistinguishesCrossingAndDisjointSegments()
	{
		bool crossing = Geometry2D.SegmentIntersect(
			new Vec3(0, 0, 0), new Vec3(10, 0, 10),
			new Vec3(0, 0, 10), new Vec3(10, 0, 0), out Vec3 point);
		Assert.True(crossing);
		Assert.Equal(5.0, point.X, 9);
		Assert.Equal(5.0, point.Z, 9);

		Assert.False(Geometry2D.SegmentIntersect(
			new Vec3(0, 0, 0), new Vec3(1, 0, 0),
			new Vec3(0, 0, 5), new Vec3(1, 0, 5), out _));
	}

	[Fact]
	public void LineIntersect_ReturnsZeroForParallelLines()
	{
		Vec3 result = Geometry2D.LineIntersect(
			new Vec3(0, 0, 0), new Vec3(10, 0, 0),
			new Vec3(0, 0, 5), new Vec3(10, 0, 5));
		Assert.Equal(Vec3.Zero, result);
	}

	[Fact]
	public void ConvexPartitioner_KeepsConvexPolygonWhole()
	{
		var square = new Polygon(new[]
		{
			new Vec3(0, 0, 0),
			new Vec3(10, 0, 0),
			new Vec3(10, 0, 10),
			new Vec3(0, 0, 10)
		});

		List<Polygon> parts = ConvexPartitioner.Partition(square);

		Assert.Single(parts);
		Assert.True(parts[0].IsConvex());
		Assert.Equal(100.0, parts[0].SignedArea(), 6);
	}

	[Fact]
	public void ConvexPartitioner_SplitsConcaveLShapeIntoConvexPieces()
	{
		var lShape = new Polygon(new[]
		{
			new Vec3(0, 0, 0),
			new Vec3(6, 0, 0),
			new Vec3(6, 0, 2),
			new Vec3(2, 0, 2),
			new Vec3(2, 0, 6),
			new Vec3(0, 0, 6)
		}).EnsureCcw();

		Assert.False(lShape.IsConvex());
		List<Polygon> parts = ConvexPartitioner.Partition(lShape);

		Assert.True(parts.Count >= 2);
		Assert.All(parts, part => Assert.True(part.IsConvex()));
		Assert.Equal(20.0, parts.Sum(part => part.SignedArea()), 5);
	}

	[Fact]
	public void ConvexPartitioner_HandlesConcaveUShapeWithoutLosingArea()
	{
		var uShape = new Polygon(new[]
		{
			new Vec3(0, 0, 0),
			new Vec3(8, 0, 0),
			new Vec3(8, 0, 8),
			new Vec3(6, 0, 8),
			new Vec3(6, 0, 2),
			new Vec3(2, 0, 2),
			new Vec3(2, 0, 8),
			new Vec3(0, 0, 8)
		}).EnsureCcw();

		List<Polygon> parts = ConvexPartitioner.Partition(uShape);

		Assert.True(parts.Count >= 3);
		Assert.All(parts, part => Assert.True(part.IsConvex()));
		// 8x8 outline minus the 4x6 notch.
		Assert.Equal(40.0, parts.Sum(part => part.SignedArea()), 4);
	}

	[Fact]
	public void ConvexPartitioner_TriangulateConcavePolygonPreservesArea()
	{
		var lShape = new Polygon(new[]
		{
			new Vec3(0, 0, 0),
			new Vec3(6, 0, 0),
			new Vec3(6, 0, 2),
			new Vec3(2, 0, 2),
			new Vec3(2, 0, 6),
			new Vec3(0, 0, 6)
		}).EnsureCcw();

		List<Polygon> triangles = ConvexPartitioner.Triangulate(lShape);

		Assert.Equal(4, triangles.Count);
		Assert.All(triangles, triangle => Assert.True(triangle.IsConvex()));
		Assert.Equal(20.0, triangles.Sum(triangle => triangle.SignedArea()), 4);
	}

	[Fact]
	public void MapProjection_CenterMapsToOrigin_AndOffsetsUseLocalMetres()
	{
		var projection = new MapProjection(50.0, 10.0, 0.0);

		Assert.Equal(Vec3.Zero, projection.Project(10.0, 50.0));

		Vec3 east = projection.Project(10.001, 50.0);
		Vec3 north = projection.Project(10.0, 50.001);

		Assert.True(east.X > 0);
		// UTM grid north differs from true north by the meridian convergence
		// (about 0.95 m drift per 71 m east at 50°N, 1° from the central meridian).
		Assert.InRange(east.Z, -2.0, 2.0);
		Assert.True(north.Z > 0);
		Assert.InRange(north.X, -2.0, 2.0);
		// 0.001 degrees of latitude is about 111.2 m on the WGS84 ellipsoid.
		Assert.InRange(north.Z, 110.9, 111.4);
	}

	[Fact]
	public void MapProjection_UsesUtmZoneFromCenterLongitude()
	{
		Assert.Equal(33, new MapProjection(50.0, 15.0, 0.0).UtmZone);
		Assert.Equal(37, new MapProjection(50.0, 37.0, 0.0).UtmZone);
		Assert.Equal(60, new MapProjection(50.0, 179.9, 0.0).UtmZone);
		Assert.Equal(1, new MapProjection(50.0, -179.9, 0.0).UtmZone);
	}

	[Fact]
	public void MapProjection_UtmDistancesMatchKnownGroundOffsets()
	{
		// 0.01 degrees of latitude is about 1111 m anywhere on the ellipsoid.
		Vec3 north = new MapProjection(50.0, 30.0, 0.0).Project(30.0, 50.01);
		Assert.InRange(north.Z, 1110.0, 1113.0);

		// 0.01 degrees of longitude at latitude 50 is about 715 m.
		Vec3 east = new MapProjection(50.0, 30.0, 0.0).Project(30.01, 50.0);
		Assert.InRange(east.X, 713.0, 718.0);
	}

	[Fact]
	public void MapProjection_UtmRoundTripsThroughUnproject()
	{
		var projection = new MapProjection(52.2297, 21.0122, 17.0);

		Vec3 point = projection.Project(21.045, 52.199);
		(double lon, double lat) = projection.Unproject(point);

		Assert.Equal(21.045, lon, 8);
		Assert.Equal(52.199, lat, 8);
	}

	[Fact]
	public void MapProjection_SouthernHemisphereKeepsNorthPositive()
	{
		Vec3 north = new MapProjection(-33.86, 151.2, 0.0).Project(151.2, -33.85);

		Assert.True(north.Z > 0);
	}

	[Fact]
	public void MapProjection_PolarLatitudesFallBackToTangentPlane()
	{
		var projection = new MapProjection(89.0, 0.0, 0.0);

		Assert.Equal(0, projection.UtmZone);
		Assert.Equal(Vec3.Zero, projection.Project(0.0, 89.0));
	}

	[Fact]
	public void MapProjection_AppliesCounterClockwiseRotation()
	{
		// A point 1 degree east rotated 90 degrees CCW (east toward north) ends up north.
		var rotated = new MapProjection(0, 0, 90);

		Vec3 point = rotated.Project(1.0, 0.0);

		Assert.Equal(0, point.X, 4);
		Assert.True(point.Z > 0);
	}

	[Theory]
	[InlineData(91, 0)]
	[InlineData(-91, 0)]
	[InlineData(0, 181)]
	[InlineData(double.NaN, 0)]
	[InlineData(0, double.NaN)]
	public void MapProjection_RejectsInvalidCoordinates(double lat, double lon)
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new MapProjection(lat, lon, 0));
	}

	[Fact]
	public void MapProjection_RejectsNonFiniteRotation()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new MapProjection(0, 0, double.PositiveInfinity));
	}
}
