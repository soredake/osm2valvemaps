namespace Osm2ValveMaps.Core;

/// <summary>
/// Ground height derived from OSM <c>ele</c> tags. OSM does not carry a DEM, so the only
/// real heights in an extract are spot values on tagged nodes and ways. This model turns
/// those scattered samples into a smooth, bounded surface:
/// <list type="bullet">
/// <item>an inverse-distance-weighted blend of the nearest samples, so flat extracts stay flat;</item>
/// <item>a hard cap of <see cref="MaxOffsetMeters"/> so a mistagged summit cannot lift a city block;</item>
/// <item>a plane fit over all samples as the drift term, so a long extract tilts gently instead of
/// jumping between isolated spot heights.</item>
/// </list>
/// Heights are metres relative to the lowest sample. Like every other layout value they are
/// physical metres, converted to engine units only by <see cref="MapOptions.UnitsPerMeter"/>.
/// </summary>
public sealed class TerrainElevation
{
	/// <summary>How far the ground may rise or fall from the reference (lowest) sample.</summary>
	public const double MaxOffsetMeters = 250.0;

	/// <summary>MAD multiplier for rejecting mistagged <c>ele</c> outliers (normal-consistent ~3.5σ).</summary>
	public const double OutlierMadScale = 3.5 * 1.4826;

	/// <summary>Floor on the outlier cut so flat terrain still rejects one absurd elevation.</summary>
	public const double MinOutlierDeviationMeters = 25.0;

	/// <summary>Median of a non-empty height array (average of the two middle values for even counts).</summary>
	private static double Median(double[] values)
	{
		double[] sorted = (double[])values.Clone();
		Array.Sort(sorted);
		int middle = sorted.Length / 2;
		return sorted.Length % 2 == 0 ? (sorted[middle - 1] + sorted[middle]) * 0.5 : sorted[middle];
	}

	/// <summary>Number of nearby samples blended per lookup; keeps a ridge from bleeding into a valley.</summary>
	private const int NeighbourCount = 8;

	private readonly Vec3[] _samples;
	// Plane fit a + b*x + c*z used as the broad drift term between and beyond samples.
	private readonly double _planeOffset;
	private readonly double _planeDx;
	private readonly double _planeDz;

	private TerrainElevation(Vec3[] samples, double baseHeight)
	{
		_samples = samples;
		BaseHeightMeters = baseHeight;
		(_planeOffset, _planeDx, _planeDz) = FitPlane(samples);
	}

	/// <summary>True when the extract carried no usable height samples.</summary>
	public static TerrainElevation Flat { get; } = new([], 0);

	public bool IsFlat => _samples.Length == 0;

	/// <summary>Lowest sampled height in metres; every other height is reported relative to it.</summary>
	public double BaseHeightMeters { get; }

	/// <summary>Count of <c>ele</c> samples that fed the model.</summary>
	public int SampleCount => _samples.Length;

	/// <summary>
	/// Builds a terrain model from projected nodes that carry <c>ele</c>. Nodes without a
	/// height are ignored, and a single sample still produces a flat surface at that height.
	/// </summary>
	public static TerrainElevation FromNodes(IEnumerable<OsmNode> nodes, MapProjection projection)
	{
		List<Vec3> raw = [];
		foreach (OsmNode node in nodes)
		{
			if (node.ElevationMeters is not double height || !double.IsFinite(height))
				continue;
			Vec3 point = projection.Project(node);
			raw.Add(new Vec3(point.X, height, point.Z));
		}

		if (raw.Count == 0)
			return Flat;

		double[] heights = new double[raw.Count];
		for (int i = 0; i < raw.Count; i++)
			heights[i] = raw[i].Y;
		double median = Median(heights);
		double mad = Median(heights.Select(h => Math.Abs(h - median)).ToArray());
		double threshold = Math.Max(OutlierMadScale * mad, MinOutlierDeviationMeters);
		List<Vec3> kept = threshold > 0 && raw.Count >= 3
			? raw.Where(p => Math.Abs(p.Y - median) <= threshold).ToList()
			: raw;
		if (kept.Count == 0)
			kept = raw;

		double lowest = kept.Min(p => p.Y);
		// Store heights relative to the lowest sample so downstream Y offsets are small numbers.
		var samples = new Vec3[kept.Count];
		for (int i = 0; i < kept.Count; i++)
			samples[i] = new Vec3(kept[i].X, kept[i].Y - lowest, kept[i].Z);
		return new TerrainElevation(samples, lowest);
	}

	/// <summary>
	/// Ground height in metres at a local map position, clamped to
	/// <see cref="MaxOffsetMeters"/> above the lowest sample.
	/// </summary>
	public double HeightAt(double x, double z)
	{
		if (_samples.Length == 0)
			return 0;

		// Always start from the drift term: over a long extract this is what keeps the
		// surface continuous between clusters instead of collapsing to each nearest point.
		double drift = _planeOffset + _planeDx * x + _planeDz * z;

		// Pick the nearest samples and blend them by inverse distance.
		Span<int> bestIndex = stackalloc int[NeighbourCount];
		Span<double> bestDistance = stackalloc double[NeighbourCount];
		for (int i = 0; i < NeighbourCount; i++)
		{
			bestIndex[i] = -1;
			bestDistance[i] = double.PositiveInfinity;
		}

		for (int i = 0; i < _samples.Length; i++)
		{
			double dx = _samples[i].X - x;
			double dz = _samples[i].Z - z;
			double distanceSquared = dx * dx + dz * dz;
			if (distanceSquared >= bestDistance[^1])
				continue;
			int slot = NeighbourCount - 1;
			while (slot > 0 && bestDistance[slot - 1] > distanceSquared)
			{
				bestDistance[slot] = bestDistance[slot - 1];
				bestIndex[slot] = bestIndex[slot - 1];
				slot--;
			}
			bestDistance[slot] = distanceSquared;
			bestIndex[slot] = i;
		}

		if (bestIndex[0] < 0)
			return Math.Clamp(drift, 0, MaxOffsetMeters);

		// If the nearest sample is effectively on top of the query point, trust it exactly.
		const double SnapDistanceSquared = 1e-4;
		if (bestDistance[0] <= SnapDistanceSquared)
			return Math.Clamp(_samples[bestIndex[0]].Y, 0, MaxOffsetMeters);

		double weightSum = 0;
		double weightedSum = 0;
		for (int i = 0; i < NeighbourCount; i++)
		{
			if (bestIndex[i] < 0)
				break;
			double weight = 1.0 / bestDistance[i];
			weightSum += weight;
			weightedSum += weight * _samples[bestIndex[i]].Y;
		}

		double local = weightedSum / weightSum;
		// Blend the local cluster with the drift term; near samples dominate, far ones follow the plane.
		double blend = Math.Clamp(1.0 / (1.0 + Math.Sqrt(bestDistance[0]) / 250.0), 0.35, 1.0);
		double height = local * blend + drift * (1.0 - blend);
		return Math.Clamp(height, 0, MaxOffsetMeters);
	}

	/// <summary>Least-squares plane a + b*x + c*z through the samples; returns (a, b, c).</summary>
	private static (double Offset, double Dx, double Dz) FitPlane(Vec3[] samples)
	{
		if (samples.Length < 3)
			return (0, 0, 0);

		double sumX = 0, sumZ = 0, sumY = 0;
		double sumXX = 0, sumXZ = 0, sumZZ = 0;
		double sumXY = 0, sumZY = 0;
		foreach (Vec3 sample in samples)
		{
			sumX += sample.X;
			sumZ += sample.Z;
			sumY += sample.Y;
			sumXX += sample.X * sample.X;
			sumXZ += sample.X * sample.Z;
			sumZZ += sample.Z * sample.Z;
			sumXY += sample.X * sample.Y;
			sumZY += sample.Z * sample.Y;
		}

		double n = samples.Length;
		// Normal equations for the three unknowns; solve with Cramer's rule.
		double a11 = sumXX, a12 = sumXZ, a13 = sumX;
		double a21 = sumXZ, a22 = sumZZ, a23 = sumZ;
		double a31 = sumX, a32 = sumZ, a33 = n;
		double b1 = sumXY, b2 = sumZY, b3 = sumY;

		double det = a11 * (a22 * a33 - a23 * a32)
			- a12 * (a21 * a33 - a23 * a31)
			+ a13 * (a21 * a32 - a22 * a31);
		if (Math.Abs(det) < 1e-9)
			return (sumY / n, 0, 0);

		double detB = b1 * (a22 * a33 - a23 * a32)
			- a12 * (b2 * a33 - a23 * b3)
			+ a13 * (b2 * a32 - a22 * b3);
		double detC = a11 * (b2 * a33 - a23 * b3)
			- b1 * (a21 * a33 - a23 * a31)
			+ a13 * (a21 * b3 - b2 * a31);
		double detD = a11 * (a22 * b3 - b2 * a32)
			- a12 * (a21 * b3 - b2 * a31)
			+ b1 * (a21 * a32 - a22 * a31);

		double dx = detB / det;
		double dz = detC / det;
		double offset = detD / det;
		if (!double.IsFinite(dx) || !double.IsFinite(dz) || !double.IsFinite(offset))
			return (sumY / n, 0, 0);

		return (offset, dx, dz);
	}
}
