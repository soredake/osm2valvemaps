namespace Osm2ValveMaps.Core;

/// <summary>
/// Smooths a sampled ground profile along a road centerline so the carriageway never
/// steps abruptly between vertices. Mirrors Arnis' road-profile step minimisation:
/// neighbouring heights may differ by at most <c>maxGrade × horizontal distance</c>,
/// and excess is relaxed symmetrically across the profile.
/// </summary>
public static class RoadProfile
{
	/// <summary>Maximum longitudinal grade (rise over run) allowed between adjacent vertices.</summary>
	public const double MaxGrade = 0.15;

	/// <summary>Relaxation passes used by <see cref="Smooth"/>.</summary>
	public const int DefaultIterations = 8;

	/// <summary>
	/// Returns a smoothed copy of <paramref name="heights"/> sampled at
	/// <paramref name="centerline"/>. Flat or degenerate profiles are returned unchanged.
	/// </summary>
	public static double[] Smooth(
		Vec3[] centerline,
		double[] heights,
		double maxGrade = MaxGrade,
		int iterations = DefaultIterations)
	{
		ArgumentNullException.ThrowIfNull(centerline);
		ArgumentNullException.ThrowIfNull(heights);

		if (heights.Length <= 1 || centerline.Length != heights.Length || maxGrade <= 0 || iterations <= 0)
			return heights;

		var result = (double[])heights.Clone();
		for (int iteration = 0; iteration < iterations; iteration++)
		{
			for (int i = 0; i + 1 < result.Length; i++)
			{
				double distance = Vec3.DistanceXZ(centerline[i], centerline[i + 1]);
				if (distance <= 1e-9)
					continue;

				double allowed = maxGrade * distance;
				double delta = result[i + 1] - result[i];
				double excess = Math.Abs(delta) - allowed;
				if (excess <= 0)
					continue;

				double shift = excess * 0.5 * Math.Sign(delta);
				result[i] += shift;
				result[i + 1] -= shift;
			}
		}

		return result;
	}
}
