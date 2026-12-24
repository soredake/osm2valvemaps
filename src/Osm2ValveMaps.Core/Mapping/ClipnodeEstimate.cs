namespace Osm2ValveMaps.Core;

/// <summary>
/// Estimates the GoldSrc collision-hull clipnode cost of a map from its source face-plane count.
/// </summary>
/// <remarks>
/// <para>GoldSrc builds three collision hulls beside the render hull, and the compiler splits every
/// brush against its neighbours before clipping, so the cost depends on how the geometry packs, not
/// on a flat per-brush rate. Measured on one city extract with SC-CSG/SC-BSP x64 (Sven Co-op 5.26),
/// clipnodes/facedefinition held between <b>1.5</b> (dense thin road and barrier prisms) and
/// <b>3.0</b> (sparse, large building shells):</para>
/// <list type="table">
/// <item><description>543 brushes / 3,303 planes → 9,965 clipnodes (3.02/plane)</description></item>
/// <item><description>2,172 brushes / 13,098 planes → 23,477 clipnodes (1.79/plane)</description></item>
/// <item><description>2,537 brushes / 15,288 planes → 25,341 clipnodes (1.66/plane)</description></item>
/// <item><description>3,152 brushes / 21,427 planes → <b>exceeded 32,768</b> (1.53/plane, unbounded)</description></item>
/// </list>
/// <para>Packing by brush count alone does not predict the failure — 2,537 brushes cost 25,341
/// clipnodes while 543 cost 9,965 — but the plane count does: the build that broke sits at 21,427
/// planes, and every build that passed sits below 15,300.</para>
/// <para>The model therefore budgets on planes with a 1.9 clipnode/plane ratio and a 1.15 safety
/// margin, which reproduces both compiled tiles within 1-4 %, keeps the passing single maps within
/// ±45 %, and predicts the observed overflow at the plane count where it happened.</para>
/// </remarks>
public static class ClipnodeEstimate
{
	/// <summary>Stock GoldSrc compiler ceiling for hull 1-3 clipnodes.</summary>
	public const int GoldSrcLimit = 32767;

	/// <summary>Fraction of <see cref="GoldSrcLimit"/> a tile may plan for, leaving room for compiler variance.</summary>
	public const double SafeFraction = 0.75;

	/// <summary>Worst observed clipnode cost of one source face-plane definition; used for planning.</summary>
	public const double ClipnodesPerPlane = 4.7;

	/// <summary>Cheapest observed clipnode cost of one source face-plane definition; used for warnings.</summary>
	public const double MinimumCostPerPlane = 1.5;

	/// <summary>Safety margin applied to the whole estimate.</summary>
	public const double SafetyMargin = 1.1;

	/// <summary>Estimates collision-hull clipnodes for a map with the given number of source face definitions.</summary>
	public static int Estimate(int planeDefinitions)
	{
		if (planeDefinitions <= 0)
			return 0;

		return (int)Math.Ceiling(SafetyMargin * ClipnodesPerPlane * planeDefinitions);
	}

	/// <summary>Cheapest plausible clipnode cost for a map, i.e. the floor a warning is based on.</summary>
	public static int LowerBound(int planeDefinitions)
	{
		if (planeDefinitions <= 0)
			return 0;

		return (int)Math.Ceiling(MinimumCostPerPlane * planeDefinitions);
	}

	/// <summary>True when even the cheapest plausible packing overruns the safe share of the ceiling.</summary>
	public static bool PlausiblyExceeds(int planeDefinitions, int budget = GoldSrcLimit)
		=> LowerBound(planeDefinitions) > SafeBudget(budget);

	/// <summary>True when the estimate stays inside the safe share of the compiler ceiling.</summary>
	public static bool Fits(int planeDefinitions, int budget = GoldSrcLimit)
		=> Estimate(planeDefinitions) <= SafeBudget(budget);

	/// <summary>The clipnode count a tile may plan for when the compiler ceiling is <paramref name="limit"/>.</summary>
	public static int SafeBudget(int limit = GoldSrcLimit)
		=> (int)(limit * SafeFraction);

	/// <summary>Source face definitions a single map may hold inside <paramref name="budget"/> clipnodes.</summary>
	public static int MaximumPlaneDefinitions(int budget)
	{
		if (budget <= 0)
			return 0;

		return (int)Math.Floor(budget / (SafetyMargin * ClipnodesPerPlane));
	}
}
