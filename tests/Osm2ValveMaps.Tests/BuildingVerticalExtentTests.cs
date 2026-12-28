using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class BuildingVerticalExtentTests
{
	[Theory]
	[InlineData(10, 4, 4, 10)]
	[InlineData(10, 0, 0, 10)]
	[InlineData(2, 1.5, 1.5, 2)]
	[InlineData(0, 0, 0, 3)]
	[InlineData(10, 12, 0, 10)]
	public void Resolve_PreservesTotalHeightAndEnsuresUsableExtrusion(double height, double minHeight, double expectedBottom, double expectedTop)
	{
		BuildingVerticalExtent extent = BuildingVerticalExtent.Resolve(height, minHeight);

		Assert.Equal(expectedBottom, extent.BottomMeters);
		Assert.Equal(expectedTop, extent.TopMeters);
	}

	[Theory]
	[InlineData("house", 3.0)]
	[InlineData("apartments", 3.0)]
	[InlineData("yes", 3.0)]
	[InlineData("retail", 4.0)]
	[InlineData("office", 4.0)]
	[InlineData("industrial", 4.0)]
	[InlineData("church", 4.0)]
	public void FloorHeightMeters_UsesKindSpecificStoreyCycle(string kind, double expected)
	{
		Assert.Equal(expected, BuildingVerticalExtent.FloorHeightMeters(kind));
	}

	[Fact]
	public void ResolveTaggedHeight_PrefersExplicitHeightThenLevelsThenDefault()
	{
		Assert.Equal(12.0, BuildingVerticalExtent.ResolveTaggedHeight(12.0, 4, "apartments"));
		Assert.Equal(12.0, BuildingVerticalExtent.ResolveTaggedHeight(null, 4, "apartments"));
		Assert.Equal(16.0, BuildingVerticalExtent.ResolveTaggedHeight(null, 4, "office"));
		Assert.Equal(15.0, BuildingVerticalExtent.ResolveTaggedHeight(null, null, "apartments"));
		Assert.Equal(7.0, BuildingVerticalExtent.ResolveTaggedHeight(null, null, "house"));
	}

	[Fact]
	public void PlausibilityGuards_RejectAbsurdOsmMeasurements()
	{
		Assert.False(BuildingVerticalExtent.IsPlausibleHeight(20_000.0));
		Assert.False(BuildingVerticalExtent.IsPlausibleHeight(double.NaN));
		Assert.False(BuildingVerticalExtent.IsPlausibleHeight(0.0));
		Assert.True(BuildingVerticalExtent.IsPlausibleHeight(10.0));

		Assert.False(BuildingVerticalExtent.IsPlausibleLevels(2_000.0));
		Assert.False(BuildingVerticalExtent.IsPlausibleLevels(double.PositiveInfinity));
		Assert.True(BuildingVerticalExtent.IsPlausibleLevels(3.0));
	}
}
