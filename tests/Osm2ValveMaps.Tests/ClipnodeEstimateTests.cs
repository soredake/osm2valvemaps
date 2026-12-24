using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class ClipnodeEstimateTests
{
	[Fact]
	public void Estimate_IsZeroForNoPlanes()
	{
		Assert.Equal(0, ClipnodeEstimate.Estimate(0));
		Assert.Equal(0, ClipnodeEstimate.Estimate(-5));
	}

	[Fact]
	public void Estimate_IsLinearInPlaneDefinitions()
	{
		// Linear, and monotone: the planning rate is a constant cost per source plane.
		int small = ClipnodeEstimate.Estimate(1000);
		int large = ClipnodeEstimate.Estimate(4000);

		Assert.True(large > small);
		// Ceiling rounding costs at most one clipnode per estimate, so allow a few.
		Assert.InRange(large, small * 4 - 4, small * 4 + 4);
	}

	[Theory]
	[InlineData(3303, 9965)]
	[InlineData(13098, 23477)]
	[InlineData(15288, 25341)]
	[InlineData(2761, 12944)]
	[InlineData(4264, 10377)]
	public void Estimate_NeverUnderPredictsAMeasuredBuild(int planes, int measured)
	{
		int estimate = ClipnodeEstimate.Estimate(planes);

		// Planning on the median ratio under-predicted a compiled tile by 29 %, which is how a
		// tile planned at the safe budget then failed on the compiler. The estimate must sit at
		// or above every build that actually compiled, without ballooning past 3x the measurement.
		Assert.True(estimate >= measured,
			$"{planes} planes estimated at {estimate}, but the build measured {measured}");
		Assert.True(estimate <= measured * 3.2,
			$"{planes} planes estimated at {estimate}, more than 3.2x the measured {measured}");
	}

	[Fact]
	public void Estimate_PredictsTheOverflowAtTheMeasuredBreakingPoint()
	{
		// 21,427 planes exceeded the ceiling; 15,288 compiled at 25,341.
		Assert.False(ClipnodeEstimate.Fits(21427));
		Assert.True(ClipnodeEstimate.Fits(ClipnodeEstimate.MaximumPlaneDefinitions(ClipnodeEstimate.SafeBudget())));
	}

	[Fact]
	public void MaximumPlaneDefinitions_StaysInsideTheBudget()
	{
		foreach (int budget in new[] { 512, 4096, 24575, 32767 })
		{
			int planes = ClipnodeEstimate.MaximumPlaneDefinitions(budget);

			Assert.True(ClipnodeEstimate.Estimate(planes) <= budget,
				$"budget {budget}: estimate for {planes} planes exceeds the budget");
			Assert.True(ClipnodeEstimate.Estimate(planes + 1) > budget,
				$"budget {budget}: {planes} is not the largest fitting plane count");
		}
	}

	[Fact]
	public void SafeBudget_LeavesTheDocumentedMargin()
	{
		Assert.Equal((int)(ClipnodeEstimate.GoldSrcLimit * ClipnodeEstimate.SafeFraction), ClipnodeEstimate.SafeBudget());
		Assert.Equal(24575, ClipnodeEstimate.SafeBudget());
	}
}
