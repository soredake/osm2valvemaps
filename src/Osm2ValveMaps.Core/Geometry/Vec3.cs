using System.Globalization;

namespace Osm2ValveMaps.Core;

/// <summary>Three-dimensional vector in map space (X east, Y up, Z north for OBJ; exporters remap axes).</summary>
public readonly record struct Vec3(double X, double Y, double Z)
{
	public static readonly Vec3 Zero = new(0, 0, 0);

	public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
	public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
	public static Vec3 operator *(Vec3 v, double s) => new(v.X * s, v.Y * s, v.Z * s);
	public static Vec3 operator *(double s, Vec3 v) => v * s;

	public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);
	public double LengthXZ => Math.Sqrt(X * X + Z * Z);

	public Vec3 Normalized()
	{
		double length = Length;
		return length > 1e-12 ? this * (1.0 / length) : Zero;
	}

	public Vec3 WithY(double y) => new(X, y, Z);

	public static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

	public static Vec3 Cross(Vec3 a, Vec3 b) => new(
		(a.Y * b.Z) - (a.Z * b.Y),
		(a.Z * b.X) - (a.X * b.Z),
		(a.X * b.Y) - (a.Y * b.X));

	public static double DistanceXZ(Vec3 a, Vec3 b)
	{
		double dx = b.X - a.X;
		double dz = b.Z - a.Z;
		return Math.Sqrt(dx * dx + dz * dz);
	}

	public static double SquaredDistanceXZ(Vec3 a, Vec3 b)
	{
		double dx = b.X - a.X;
		double dz = b.Z - a.Z;
		return dx * dx + dz * dz;
	}

	public override string ToString() => $"{Format(X)} {Format(Y)} {Format(Z)}";

	/// <summary>Formats a number with an invariant decimal point for map files.</summary>
	public static string Format(double value)
	{
		// Round away floating-point noise from projection and rotation; six decimals of a
		// Hammer unit is far below anything a level editor or compiler cares about.
		double rounded = Math.Round(value, 6, MidpointRounding.AwayFromZero);
		if (rounded == 0)
			rounded = 0; // normalise negative zero
		return rounded.ToString("0.######", CultureInfo.InvariantCulture);
	}
}
