using System.Globalization;

namespace Osm2ValveMaps.Core;

/// <summary>
/// Projects WGS84 coordinates to a local tangent plane in metres centred on the map.
/// X points east, Z points north before the optional counter-clockwise rotation (east toward north).
/// </summary>
public sealed class MapProjection
{
	public const double EarthRadiusMeters = 6_371_000.0;
	private const double DegreesToRadians = Math.PI / 180.0;

	private readonly double _metersPerDegree;
	private readonly double _longitudeFactor;
	private readonly double _rotationRadians;

	public MapProjection(double centerLat, double centerLon, double rotationDegrees)
	{
		if (!double.IsFinite(centerLat) || centerLat < -90 || centerLat > 90)
			throw new ArgumentOutOfRangeException(nameof(centerLat));
		if (!double.IsFinite(centerLon) || centerLon < -180 || centerLon > 180)
			throw new ArgumentOutOfRangeException(nameof(centerLon));
		if (!double.IsFinite(rotationDegrees))
			throw new ArgumentOutOfRangeException(nameof(rotationDegrees));

		CenterLat = centerLat;
		CenterLon = centerLon;
		RotationDegrees = rotationDegrees;
		_metersPerDegree = EarthRadiusMeters * DegreesToRadians;
		_longitudeFactor = Math.Cos(centerLat * DegreesToRadians);
		_rotationRadians = rotationDegrees * DegreesToRadians;
	}

	public double CenterLat { get; }
	public double CenterLon { get; }
	public double RotationDegrees { get; }

	public Vec3 Project(OsmNode node) => Project(node.Lon, node.Lat);

	public Vec3 Project(double lon, double lat)
	{
		double x = (lon - CenterLon) * _metersPerDegree * _longitudeFactor;
		double z = (lat - CenterLat) * _metersPerDegree;
		Vec3 point = new(x, 0, z);
		return Math.Abs(_rotationRadians) > double.Epsilon
			? Geometry2D.RotateXZ(point, _rotationRadians)
			: point;
	}

	/// <summary>Inverts <see cref="Project(double, double)"/>: local map metres back to longitude and latitude.</summary>
	public (double Longitude, double Latitude) Unproject(Vec3 point)
	{
		Vec3 local = Math.Abs(_rotationRadians) > double.Epsilon
			? Geometry2D.RotateXZ(point, -_rotationRadians)
			: point;
		double lon = CenterLon + local.X / (_metersPerDegree * _longitudeFactor);
		double lat = CenterLat + local.Z / _metersPerDegree;
		return (lon, lat);
	}
}
