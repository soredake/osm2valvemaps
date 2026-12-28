using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class MapProjectionTests
{
	[Fact]
	public void Project_PreservesEastWestDistancesInMetres_AtHighLatitude()
	{
		double centerLat = 60.0;
		double centerLon = 30.0;
		var projection = new MapProjection(centerLat, centerLon, 0);

		Vec3 west = projection.Project(centerLon, centerLat);
		Vec3 east = projection.Project(centerLon + 0.001, centerLat);
		double distance = VectorDistanceXZ(west, east);

		Assert.InRange(distance, 55.0, 57.0);
	}

	[Fact]
	public void Project_PreservesNorthSouthDistancesInMetres()
	{
		double centerLat = 60.0;
		double centerLon = 30.0;
		var projection = new MapProjection(centerLat, centerLon, 0);

		Vec3 south = projection.Project(centerLon, centerLat - 0.001);
		Vec3 north = projection.Project(centerLon, centerLat + 0.001);
		double distance = VectorDistanceXZ(south, north);

		Assert.InRange(distance, 220.0, 225.0);
	}

	[Fact]
	public void Project_ScalesLongitudeByLatitudeFactor()
	{
		double centerLat = 60.0;
		double centerLon = 30.0;
		var projection = new MapProjection(centerLat, centerLon, 0);

		Vec3 west = projection.Project(centerLon, centerLat);
		Vec3 east = projection.Project(centerLon + 0.001, centerLat);
		Vec3 south = projection.Project(centerLon, centerLat - 0.001);
		Vec3 north = projection.Project(centerLon, centerLat + 0.001);

		double eastWest = VectorDistanceXZ(west, east);
		double northSouth = VectorDistanceXZ(south, north);

		double expectedRatio = Math.Cos(centerLat * Math.PI / 180.0);
		// Note: UTM northing scale factor 0.9996 vs easting gives expected ratio ~0.25 at 0.002 degrees total span
		Assert.InRange(eastWest / northSouth, 0.24, 0.26);
	}

	[Fact]
	public void RoundTrip_ReturnsOriginalCoordinates_AtHighLatitude()
	{
		double centerLat = 71.5;
		double centerLon = -23.0;
		var projection = new MapProjection(centerLat, centerLon, 15.0);

		Vec3 point = projection.Project(centerLon + 0.0023, centerLat - 0.0041);
		var (lon, lat) = projection.Unproject(point);

		Assert.Equal(centerLon + 0.0023, lon, 7);
		Assert.Equal(centerLat - 0.0041, lat, 7);
	}

	[Fact]
	public void Project_AppliesRotation_And_Unproject_RecoversOriginalPosition()
	{
		double centerLat = 50.0;
		double centerLon = 30.0;
		var projection = new MapProjection(centerLat, centerLon, 30.0);

		Vec3 point = projection.Project(centerLon + 0.001, centerLat + 0.001);
		var (lon, lat) = projection.Unproject(point);

		Assert.Equal(centerLon + 0.001, lon, 7);
		Assert.Equal(centerLat + 0.001, lat, 7);
	}

	[Fact]
	public void Project_PolarFallback_RoundTrips()
	{
		double centerLat = 89.5;
		double centerLon = 10.0;
		var projection = new MapProjection(centerLat, centerLon, 0);

		Vec3 point = projection.Project(centerLon + 0.001, centerLat + 0.0005);
		var (lon, lat) = projection.Unproject(point);

		Assert.Equal(centerLon + 0.001, lon, 6);
		Assert.Equal(centerLat + 0.0005, lat, 6);
	}

	private static double VectorDistanceXZ(Vec3 a, Vec3 b)
	{
		double dx = a.X - b.X;
		double dz = a.Z - b.Z;
		return Math.Sqrt(dx * dx + dz * dz);
	}
}