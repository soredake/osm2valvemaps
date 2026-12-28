namespace Osm2ValveMaps.Core;

/// <summary>
/// Levels a water surface along a linear waterway so the stream or canal sits flat at one
/// elevation instead of following every ground bump. Mirrors Arnis' water leveling: the
/// surface is pinned to the median of the sampled bank profile.
/// </summary>
public static class WaterSurface
{
	/// <summary>
	/// Returns a profile of the same length with every sample set to the profile median.
	/// Empty or single-sample profiles are returned unchanged.
	/// </summary>
	public static double[] Level(double[] profile)
	{
		ArgumentNullException.ThrowIfNull(profile);
		if (profile.Length <= 1)
			return profile;

		double[] sorted = (double[])profile.Clone();
		Array.Sort(sorted);
		int middle = sorted.Length / 2;
		double level = sorted.Length % 2 == 0 ? (sorted[middle - 1] + sorted[middle]) * 0.5 : sorted[middle];

		var leveled = new double[profile.Length];
		Array.Fill(leveled, level);
		return leveled;
	}
}
