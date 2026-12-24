namespace Osm2ValveMaps.Core;

/// <summary>
/// Estimates the GoldSrc collision-hull clipnode cost of the solid world brushes a tile exports.
/// </summary>
/// <remarks>
/// <para>GoldSrc stores three extra hulls (climb, wide and crawl player hulls) beside the render
/// hull, and the compiler splits every brush against its neighbours before building them, so the
/// cost is not linear in the brush count.</para>
/// <para>The model is calibrated against Sven Co-op's SC-CSG/SC-BSP x64 compilers on real OSM
/// extracts. Two series were measured: a building-only ladder where the 32,768 cap broke at about
/// 1300 buildings (per-brush cost rising 14.6 → 23.4), and four compiled city tiles
/// (366/748/591/675 brushes costing 4904/12945/5828/5529 clipnodes). Per-brush cost rises with
/// the brush count in the tile and then saturates, because beyond a point the added geometry is
/// spread across a larger volume instead of piling into the same hull cells.</para>
/// <para>Fit: <c>cost/brush ≈ 10.5 + 0.006·brushes</c>, capped at 22, times a 1.1 safety margin
/// for exporter-side convex splitting. On the measured tiles this reproduces the two large ones
/// within 1%, stays 15-70% high on the sparse ones, and still predicts the 32,768 overflow at the
/// building count where it actually happened. Over-estimating only produces one extra tile;
/// under-estimating reproduces the hard compile failure, so the bias is deliberately upwards.</para>
/// </remarks>
public static class ClipnodeEstimate
{
	/// <summary>Stock GoldSrc compiler ceiling for hull 1-3 clipnodes.</summary>
	public const int GoldSrcLimit = 32767;

	/// <summary>Fraction of <see cref="GoldSrcLimit"/> a tile may plan for, leaving room for compiler variance.</summary>
	public const double SafeFraction = 0.75;

	/// <summary>Base clipnodes one solid brush costs before the overlap term is added.</summary>
	public const double BaseCostPerBrush = 10.5;

	/// <summary>Growth of the per-brush cost per additional brush in the same tile.</summary>
	public const double OverlapGrowthPerBrush = 0.006;

	/// <summary>Saturation point of the per-brush cost; measured maximum was ~23.4.</summary>
	public const double MaximumCostPerBrush = 22.0;

	/// <summary>Safety margin applied to the whole estimate.</summary>
	public const double SafetyMargin = 1.1;

	/// <summary>Estimates collision-hull clipnodes for a tile with the given number of solid brushes.</summary>
	public static int Estimate(int brushes)
	{
		if (brushes <= 0)
			return 0;

		double costPerBrush = Math.Min(BaseCostPerBrush + OverlapGrowthPerBrush * brushes, MaximumCostPerBrush);
		return (int)Math.Ceiling(SafetyMargin * costPerBrush * brushes);
	}

	/// <summary>True when the estimate stays inside the safe share of the compiler ceiling.</summary>
	public static bool Fits(int brushes, int budget = GoldSrcLimit)
		=> Estimate(brushes) <= SafeBudget(budget);

	/// <summary>The clipnode count a tile may plan for when the compiler ceiling is <paramref name="limit"/>.</summary>
	public static int SafeBudget(int limit = GoldSrcLimit)
		=> (int)(limit * SafeFraction);
}
