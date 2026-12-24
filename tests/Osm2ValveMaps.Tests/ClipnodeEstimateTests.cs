using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class ClipnodeEstimateTests
{
	[Fact]
	public void Estimate_IsZeroForNoBrushes()
	{
		Assert.Equal(0, ClipnodeEstimate.Estimate(0));
		Assert.Equal(0, ClipnodeEstimate.Estimate(-5));
	}

	[Fact]
	public void Estimate_GrowsSuperlinearly()
	{
		int small = ClipnodeEstimate.Estimate(400);
		int large = ClipnodeEstimate.Estimate(800);

		Assert.True(large > small * 2, "per-brush cost should rise with brush count");
	}

	[Theory]
	[InlineData(400, 5829)]
	[InlineData(800, 14265)]
	[InlineData(1200, 25974)]
	public void Estimate_TracksTheMeasuredBuildingLadder(int brushes, int measured)
	{
		int estimate = ClipnodeEstimate.Estimate(brushes);

		Assert.InRange(estimate, measured * 0.7, measured * 1.35);
	}

	[Fact]
	public void Estimate_PredictsTheOverflowAtTheMeasuredBreakingPoint()
	{
		// 1,300 brushes compiled to 30,392 clipnodes and the next step exceeded the
		// 32,768 ceiling; the safe budget must reject that range well before it.
		Assert.False(ClipnodeEstimate.Fits(1300));
		Assert.True(ClipnodeEstimate.Fits(1000));
	}

	[Fact]
	public void SafeBudget_LeavesTheDocumentedMargin()
	{
		Assert.Equal((int)(ClipnodeEstimate.GoldSrcLimit * ClipnodeEstimate.SafeFraction), ClipnodeEstimate.SafeBudget());
		Assert.Equal(24575, ClipnodeEstimate.SafeBudget());
	}
}
