using System.Globalization;

namespace Osm2ValveMaps.Core;

/// <summary>
/// Projects WGS84 coordinates to local metres centred on the map. Uses a UTM zone
/// (Transverse Mercator, WGS84 ellipsoid) picked from the centre longitude, so
/// north/east distances stay metric over city-sized and regional extracts.
/// X points east, Z points north before the optional counter-clockwise rotation.
/// Points beyond the UTM latitude range (±84°) fall back to a local tangent plane.
/// </summary>
public sealed class MapProjection
{
	// Kept for the polar fallback and for callers that compare scale by hand.
	public const double EarthRadiusMeters = 6_371_000.0;
	private const double DegreesToRadians = Math.PI / 180.0;
	private const double Wgs84SemiMajor = 6_378_137.0;
	private const double Wgs84Flattening = 1.0 / 298.257223563;
	private const double Wgs84EccentricitySquared = Wgs84Flattening * (2.0 - Wgs84Flattening);
	private const double Utmlk0 = 0.9996;
	private const double FalseEasting = 500_000.0;
	private const double FalseNorthing = 10_000_000.0;
	private const double UtnMaxLatitude = 84.0;

	private readonly double _metersPerDegree;
	private readonly double _longitudeFactor;
	private readonly double _rotationRadians;
	private readonly bool _useUtm;
	private readonly bool _south;
	private readonly int _zone;
	private readonly double _centralMeridian;
	private readonly double _originEasting;
	private readonly double _originNorthing;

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
		_rotationRadians = rotationDegrees * DegreesToRadians;
		_useUtm = Math.Abs(centerLat) <= UtnMaxLatitude;
		_south = centerLat < 0;

		if (_useUtm)
		{
			_zone = Math.Clamp((int)Math.Floor((centerLon + 180.0) / 6.0) + 1, 1, 60);
			_centralMeridian = -180.0 + (_zone - 1) * 6.0 + 3.0;
			(_originEasting, _originNorthing) = Forward(centerLat, centerLon);
		}
		else
		{
			_zone = 0;
			_centralMeridian = 0;
			_metersPerDegree = EarthRadiusMeters * DegreesToRadians;
			_longitudeFactor = Math.Cos(centerLat * DegreesToRadians);
		}
	}

	public double CenterLat { get; }
	public double CenterLon { get; }
	public double RotationDegrees { get; }

	/// <summary>UTM zone used for the map, or 0 for the polar tangent-plane fallback.</summary>
	public int UtmZone => _zone;

	public Vec3 Project(OsmNode node) => Project(node.Lon, node.Lat);

	public Vec3 Project(double lon, double lat)
	{
		double x;
		double z;
		if (_useUtm)
		{
			(double easting, double northing) = Forward(lat, lon);
			x = easting - _originEasting;
			z = northing - _originNorthing;
		}
		else
		{
			x = (lon - CenterLon) * _metersPerDegree * _longitudeFactor;
			z = (lat - CenterLat) * _metersPerDegree;
		}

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
		if (_useUtm)
		{
			double easting = _originEasting + local.X;
			double northing = _originNorthing + local.Z;
			(double lat, double lon) = Inverse(easting, northing);
			return (lon, lat);
		}

		double tangentLon = CenterLon + local.X / (_metersPerDegree * _longitudeFactor);
		double tangentLat = CenterLat + local.Z / _metersPerDegree;
		return (tangentLon, tangentLat);
	}

	private (double Easting, double Northing) Forward(double lat, double lon)
	{
		double phi = lat * DegreesToRadians;
		double lambda = lon * DegreesToRadians;
		double lambda0 = _centralMeridian * DegreesToRadians;

		double sinPhi = Math.Sin(phi);
		double cosPhi = Math.Cos(phi);
		double tanPhi = Math.Tan(phi);
		double e2 = Wgs84EccentricitySquared;
		double ep2 = e2 / (1.0 - e2);

		double n = Wgs84SemiMajor / Math.Sqrt(1.0 - e2 * sinPhi * sinPhi);
		double t = tanPhi * tanPhi;
		double c = ep2 * cosPhi * cosPhi;
		double a = (lambda - lambda0) * cosPhi;

		double m = Wgs84SemiMajor * (
			(1.0 - e2 / 4.0 - 3.0 * e2 * e2 / 64.0 - 5.0 * e2 * e2 * e2 / 256.0) * phi
			- (3.0 * e2 / 8.0 + 3.0 * e2 * e2 / 32.0 + 45.0 * e2 * e2 * e2 / 1024.0) * Math.Sin(2.0 * phi)
			+ (15.0 * e2 * e2 / 256.0 + 45.0 * e2 * e2 * e2 / 1024.0) * Math.Sin(4.0 * phi)
			- (35.0 * e2 * e2 * e2 / 3072.0) * Math.Sin(6.0 * phi));

		double easting = Utmlk0 * n * (
			a
			+ (1.0 - t + c) * Math.Pow(a, 3) / 6.0
			+ (5.0 - 18.0 * t + t * t + 72.0 * c - 58.0 * ep2) * Math.Pow(a, 5) / 120.0)
			+ FalseEasting;

		double northing = Utmlk0 * (
			m
			+ n * tanPhi * (
				a * a / 2.0
				+ (5.0 - t + 9.0 * c + 4.0 * c * c) * Math.Pow(a, 4) / 24.0
				+ (61.0 - 58.0 * t + t * t + 600.0 * c - 330.0 * ep2) * Math.Pow(a, 6) / 720.0));

		if (_south)
			northing += FalseNorthing;

		return (easting, northing);
	}

	private (double Latitude, double Longitude) Inverse(double easting, double northing)
	{
		double e2 = Wgs84EccentricitySquared;
		double ep2 = e2 / (1.0 - e2);
		double x = easting - FalseEasting;
		double y = northing - (_south ? FalseNorthing : 0.0);
		double m = y / Utmlk0;

		double mu = m / (Wgs84SemiMajor * (1.0 - e2 / 4.0 - 3.0 * e2 * e2 / 64.0 - 5.0 * e2 * e2 * e2 / 256.0));
		double e1 = (1.0 - Math.Sqrt(1.0 - e2)) / (1.0 + Math.Sqrt(1.0 - e2));

		double phi1 = mu
			+ (3.0 * e1 / 2.0 - 27.0 * Math.Pow(e1, 3) / 32.0) * Math.Sin(2.0 * mu)
			+ (21.0 * e1 * e1 / 16.0 - 55.0 * Math.Pow(e1, 4) / 32.0) * Math.Sin(4.0 * mu)
			+ (151.0 * Math.Pow(e1, 3) / 96.0) * Math.Sin(6.0 * mu)
			+ (1097.0 * Math.Pow(e1, 4) / 512.0) * Math.Sin(8.0 * mu);

		double sinPhi1 = Math.Sin(phi1);
		double cosPhi1 = Math.Cos(phi1);
		double tanPhi1 = Math.Tan(phi1);
		double c1 = ep2 * cosPhi1 * cosPhi1;
		double t1 = tanPhi1 * tanPhi1;
		double n1 = Wgs84SemiMajor / Math.Sqrt(1.0 - e2 * sinPhi1 * sinPhi1);
		double r1 = Wgs84SemiMajor * (1.0 - e2) / Math.Pow(1.0 - e2 * sinPhi1 * sinPhi1, 1.5);
		double d = x / (n1 * Utmlk0);

		double lat = phi1 - (n1 * tanPhi1 / r1) * (
			d * d / 2.0
			- (5.0 + 3.0 * t1 + 10.0 * c1 - 4.0 * c1 * c1 - 9.0 * ep2) * Math.Pow(d, 4) / 24.0
			+ (61.0 + 90.0 * t1 + 298.0 * c1 + 45.0 * t1 * t1 - 252.0 * ep2 - 3.0 * c1 * c1) * Math.Pow(d, 6) / 720.0);

		double lon = _centralMeridian * DegreesToRadians + (
			d
			- (1.0 + 2.0 * t1 + c1) * Math.Pow(d, 3) / 6.0
			+ (5.0 - 2.0 * c1 + 28.0 * t1 - 3.0 * c1 * c1 + 8.0 * ep2 + 24.0 * t1 * t1) * Math.Pow(d, 5) / 120.0) / cosPhi1;

		return (lat / DegreesToRadians, lon / DegreesToRadians);
	}
}
