using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

public class RoofGeometryTests
{
	[Theory]
	[InlineData("gabled", RoofGeometry.RoofForm.Ridge)]
	[InlineData("gambrel", RoofGeometry.RoofForm.Ridge)]
	[InlineData("saltbox", RoofGeometry.RoofForm.Ridge)]
	[InlineData("half-hipped", RoofGeometry.RoofForm.Ridge)]
	[InlineData("skillion", RoofGeometry.RoofForm.Shed)]
	[InlineData("mansard", RoofGeometry.RoofForm.Mansard)]
	[InlineData("hipped", RoofGeometry.RoofForm.Pyramid)]
	[InlineData("pyramidal", RoofGeometry.RoofForm.Pyramid)]
	[InlineData("dome", RoofGeometry.RoofForm.Pyramid)]
	[InlineData("cone", RoofGeometry.RoofForm.Pyramid)]
	[InlineData("flat", RoofGeometry.RoofForm.Flat)]
	[InlineData("", RoofGeometry.RoofForm.Flat)]
	public void Form_MapsOsmRoofShapeToBuildableForm(string shape, RoofGeometry.RoofForm expected)
	{
		Assert.Equal(expected, RoofGeometry.Form(shape));
	}

	[Fact]
	public void EaveTopMeters_SubtractsExplicitRoofHeightFromTotalHeight()
	{
		var building = new OsmBuilding(1, new long[] { 1, 2, 3, 4 }, 10, 0, 1, false)
		{
			RoofShape = "gabled",
			RoofHeight = 2.5
		};

		double eave = RoofGeometry.EaveTopMeters(building, 0, 10, 2.5);
		Assert.Equal(7.5, eave);

		Assert.Equal(10.0, RoofGeometry.ApexTopMeters(building, 10, 2.5));
	}

	[Fact]
	public void EaveTopMeters_KeepsTotalHeightWhenRoofHeightIsInferred()
	{
		var building = new OsmBuilding(1, new long[] { 1, 2, 3, 4 }, 10, 0, 1, false)
		{
			RoofShape = "gabled"
		};

		Assert.Equal(10.0, RoofGeometry.EaveTopMeters(building, 0, 10, 2.5));
		Assert.Equal(12.5, RoofGeometry.ApexTopMeters(building, 10, 2.5));
	}

	[Fact]
	public void EaveTopMeters_NeverDropsToOrBelowMinHeight()
	{
		var building = new OsmBuilding(1, new long[] { 1, 2, 3, 4 }, 3, 2, 1, false)
		{
			RoofShape = "gabled",
			RoofHeight = 5.0
		};

		Assert.Equal(3.0, RoofGeometry.EaveTopMeters(building, 2, 3, 5.0));
	}

	[Fact]
	public void Inset_ShrinksFootprintTowardCentroid()
	{
		Vec3[] ring =
		[
			new Vec3(0, 0, 0),
			new Vec3(10, 0, 0),
			new Vec3(10, 0, 10),
			new Vec3(0, 0, 10)
		];

		Vec3[] inset = RoofGeometry.Inset(ring, 0.35);

		Assert.Equal(1.75, inset[0].X, 6);
		Assert.Equal(1.75, inset[0].Z, 6);
		Assert.Equal(8.25, inset[2].X, 6);
		Assert.Equal(8.25, inset[2].Z, 6);
	}
}