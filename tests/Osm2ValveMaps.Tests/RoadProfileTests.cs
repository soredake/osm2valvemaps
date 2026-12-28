using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class RoadProfileTests
{
	private static Vec3 P(double x) => new(x, 0, 0);

	[Fact]
	public void Smooth_LimitsSteepStepToMaxGrade()
	{
		Vec3[] line = [P(0), P(100)];
		double[] heights = [0, 50];

		double[] smoothed = RoadProfile.Smooth(line, heights, maxGrade: 0.15);

		Assert.Equal(15.0, smoothed[1] - smoothed[0], 6);
	}

	[Fact]
	public void Smooth_LeavesGentleProfileAlone()
	{
		Vec3[] line = [P(0), P(100), P(200)];
		double[] heights = [0, 5, 8];

		double[] smoothed = RoadProfile.Smooth(line, heights);

		Assert.Equal(heights, smoothed);
	}

	[Fact]
	public void Smooth_ReturnsFlatProfileUnchanged()
	{
		Vec3[] line = [P(0), P(50)];
		double[] heights = [12, 12];

		Assert.Equal(heights, RoadProfile.Smooth(line, heights));
	}

	[Fact]
	public void ResolveRoadWidth_PrefersExplicitPlausibleWidth()
	{
		Assert.Equal(8.5, RealisticDimensions.ResolveRoadWidth("primary", 8.5, 4));
		Assert.Equal(9.5, RealisticDimensions.ResolveRoadWidth("primary", 500, null));
	}

	[Fact]
	public void ResolveRoadWidth_ScalesLanesByClassAndClamps()
	{
		Assert.Equal(7.0, RealisticDimensions.ResolveRoadWidth("primary", null, 2), 6);
		Assert.Equal(6.0, RealisticDimensions.ResolveRoadWidth("residential", null, 2), 6);
		Assert.Equal(30.0, RealisticDimensions.ResolveRoadWidth("motorway", null, 100), 6);
	}

	[Fact]
	public void ResolveRoadWidth_FallsBackToRoadClassDefault()
	{
		Assert.Equal(6.5, RealisticDimensions.ResolveRoadWidth("residential", null, null));
		Assert.Equal(6.5, RealisticDimensions.ResolveRoadWidth("residential", -1, 0));
	}
}
