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
}
