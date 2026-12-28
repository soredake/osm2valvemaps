namespace Osm2ValveMaps.Core;

/// <summary>
/// Shared pitched-roof helpers for exporters. OSM roof:shape is approximated with a
/// pyramidal cap over each convex footprint part so the result is always valid brush
/// geometry in GoldSrc and Source.
/// </summary>
public static class RoofGeometry
{
	public static bool IsPitched(string? shape)
	{
		if (string.IsNullOrWhiteSpace(shape))
			return false;
		string normalised = shape.Trim().ToLowerInvariant();
		return normalised is not ("flat" or "no" or "none" or "0");
	}

	public static double HeightMeters(PlacedBuilding building, Polygon part)
	{
		if (building.Source.RoofHeight is > 0 and double explicitHeight)
			return explicitHeight;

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
		double span = Math.Min(maxX - minX, maxZ - minZ);
		return Math.Clamp(span * 0.25, 0.8, 6.0);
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
}
