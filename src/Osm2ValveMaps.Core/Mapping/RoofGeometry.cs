namespace Osm2ValveMaps.Core;

/// <summary>
/// Shared pitched-roof helpers for exporters. Every supported OSM <c>roof:shape</c> is turned
/// into convex brush caps: a pyramid for hip/pyramidal/cone/dome, a ridge (gable) for
/// gabled/half-hipped/round, and a shed slope for skillion. Unsupported shapes fall back to a
/// pyramid so the footprint always stays watertight in GoldSrc and Source.
/// </summary>
public static class RoofGeometry
{
	public enum RoofForm
	{
		Flat,
		Pyramid,
		Ridge,
		Shed,
	}

	public static bool IsPitched(string? shape)
	{
		if (string.IsNullOrWhiteSpace(shape))
			return false;
		return Form(shape) != RoofForm.Flat;
	}

	/// <summary>Maps an OSM roof:shape value onto one of the four buildable forms.</summary>
	public static RoofForm Form(string? shape)
	{
		if (string.IsNullOrWhiteSpace(shape))
			return RoofForm.Flat;
		return shape.Trim().ToLowerInvariant() switch
		{
			"flat" or "no" or "none" or "0" => RoofForm.Flat,
			"gabled" or "gable" or "half-hipped" or "half_hipped" or "round" or "onion" => RoofForm.Ridge,
			"skillion" or "shed" or "lean_to" => RoofForm.Shed,
			// hipped, pyramidal, cone, dome and unknown shapes share the pyramid cap.
			_ => RoofForm.Pyramid,
		};
	}

	public static double HeightMeters(PlacedBuilding building, Polygon part)
	{
		if (building.Source.RoofHeight is > 0 and double explicitHeight)
			return explicitHeight;

		double span = Span(part);
		// roof:angle describes the slope; rise = half the short span * tan(angle).
		if (building.Source.RoofAngleDegrees is > 0 and double angle)
		{
			double rise = span * 0.5 * Math.Tan(angle * Math.PI / 180.0);
			return Math.Clamp(rise, 0.4, 15.0);
		}
		// 30° is the common residential pitch when neither roof:height nor roof:angle is set.
		return Math.Clamp(span * 0.5 * Math.Tan(30 * Math.PI / 180.0), 0.8, 6.0);
	}

	/// <summary>Shortest footprint side, used as the roof span for slope and fallback height.</summary>
	public static double Span(Polygon part)
	{
		double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
		double minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;
		for (int i = 0; i < part.Count; i++)
		{
			Vec3 p = part.At(i);
			minX = Math.Min(minX, p.X);
			maxX = Math.Max(maxX, p.X);
			minZ = Math.Min(minZ, p.Z);
			maxZ = Math.Max(maxZ, p.Z);
		}
		return Math.Min(maxX - minX, maxZ - minZ);
	}

	public static Vec3 Apex(Vec3[] points)
	{
		double x = 0, z = 0;
		foreach (Vec3 p in points)
		{
			x += p.X;
			z += p.Z;
		}
		return new Vec3(x / points.Length, 0, z / points.Length);
	}

	/// <summary>
	/// Chooses the ridge axis: <c>roof:direction</c> is the compass degree the ridge descends
	/// toward, <c>roof:orientation=across</c> swaps the default long-side alignment.
	/// </summary>
	public static Vec3 RidgeAxis(OsmBuilding source, Polygon part)
	{
		if (source.RoofDirectionDegrees is double direction)
		{
			// OSM compass degrees are clockwise from north (+Z in map space).
			double radians = direction * Math.PI / 180.0;
			return new Vec3(Math.Sin(radians), 0, Math.Cos(radians)).Normalized();
		}

		double minX = double.PositiveInfinity, maxX = double.NegativeInfinity;
		double minZ = double.PositiveInfinity, maxZ = double.NegativeInfinity;
		for (int i = 0; i < part.Count; i++)
		{
			Vec3 p = part.At(i);
			minX = Math.Min(minX, p.X);
			maxX = Math.Max(maxX, p.X);
			minZ = Math.Min(minZ, p.Z);
			maxZ = Math.Max(maxZ, p.Z);
		}
		bool alongX = (maxX - minX) >= (maxZ - minZ);
		if (string.Equals(source.RoofOrientation, "across", StringComparison.OrdinalIgnoreCase))
			alongX = !alongX;
		return alongX ? new Vec3(1, 0, 0) : new Vec3(0, 0, 1);
	}
}
