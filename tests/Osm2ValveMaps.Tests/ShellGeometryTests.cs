using Osm2ValveMaps.Core;
using Osm2ValveMaps.Cli;

namespace Osm2ValveMaps.Tests;

public class ShellGeometryTests
{
	[Fact]
	public void EmptyLayout_ProducesCentredBoxWithinWorldLimits()
	{
		MapLayout layout = TestHelpers.Layout();
		var options = new MapOptions { Target = MapTarget.Hl1 };

		ShellGeometry shell = ShellGeometry.Compute(layout, options, options.TargetProfile, ".map (hl1)");

		Assert.False(shell.HasBuildings);
		Assert.Equal(new Vec3(-576, -576, -64), shell.OuterMin);
		Assert.Equal(new Vec3(576, 576, 576), shell.OuterMax);
		Assert.Equal(new Vec3(-512, -512, 0), shell.InnerMin);
		Assert.Equal(new Vec3(512, 512, 512), shell.InnerMax);
		Assert.Equal(Vec3.Zero, shell.SpawnPlanPosition);
		Assert.Equal(6, shell.Boxes.Count);
	}

	[Fact]
	public void BuildingLayout_WrapsGeometryWithPaddingAndThickness()
	{
		MapLayout layout = TestHelpers.SimpleLayout(height: 10);
		var options = new MapOptions { Target = MapTarget.Hl1 };

		ShellGeometry shell = ShellGeometry.Compute(layout, options, options.TargetProfile, ".map (hl1)");

		// 10 m building at the GoldSrc profile default (39.3675 HU/m).
		Assert.True(shell.HasBuildings);
		Assert.Equal(new Vec3(-192, -192, -64), shell.OuterMin);
		Assert.Equal(new Vec3(585.675, 585.675, 585.675), shell.OuterMax);
		Assert.Equal(new Vec3(-128, -128, 0), shell.InnerMin);
		Assert.Equal(new Vec3(521.675, 521.675, 521.675), shell.InnerMax);
		// Spawn sits just outside the building extents and inside the wall.
		Assert.Equal(-64, shell.SpawnPlanPosition.X);
		Assert.Equal(5 * options.UnitsPerMeter, shell.SpawnPlanPosition.Y, 6);
		Assert.Equal(10 * options.UnitsPerMeter + 64, shell.LightOrigin.Z, 6);
		Assert.Equal(6, shell.Boxes.Count);
	}

	[Fact]
	public void Boxes_AreNonOverlapping()
	{
		MapLayout layout = TestHelpers.SimpleLayout();
		var options = new MapOptions { Target = MapTarget.Hl2 };
		ShellGeometry shell = ShellGeometry.Compute(layout, options, options.TargetProfile, "VMF (hl2)");
		IReadOnlyList<(Vec3 Min, Vec3 Max)> boxes = shell.Boxes;

		for (int i = 0; i < boxes.Count; i++)
		{
			Assert.True(boxes[i].Min.X < boxes[i].Max.X && boxes[i].Min.Y < boxes[i].Max.Y && boxes[i].Min.Z < boxes[i].Max.Z);
			for (int j = i + 1; j < boxes.Count; j++)
			{
				bool overlaps =
					boxes[i].Min.X < boxes[j].Max.X && boxes[i].Max.X > boxes[j].Min.X &&
					boxes[i].Min.Y < boxes[j].Max.Y && boxes[i].Max.Y > boxes[j].Min.Y &&
					boxes[i].Min.Z < boxes[j].Max.Z && boxes[i].Max.Z > boxes[j].Min.Z;
				Assert.False(overlaps, $"Shell boxes {i} and {j} overlap.");
			}
		}
	}

	[Fact]
	public void WorldLimit_Hl1RejectsLargeCity_ButHl2AndSvenAllowIt()
	{
		// A 200 m building reaches 6000 units before padding, beyond vanilla GoldSrc ±4096.
		MapLayout layout = TestHelpers.SimpleLayout(maxX: 200, maxZ: 10, height: 10);
		var options = new MapOptions { Target = MapTarget.Hl1 };

		MapLimitException error = Assert.Throws<MapLimitException>(
			() => ShellGeometry.Compute(layout, options, TargetProfile.Hl1, ".map (hl1)"));
		Assert.Contains("±4096", error.Message);
		Assert.Contains("--scale", error.Message);
		Assert.Contains("hl1", error.Message);

		// The same geometry fits in Source ±16384 and Sven ±131072.
		ShellGeometry hl2 = ShellGeometry.Compute(layout, options.WithTarget(MapTarget.Hl2), TargetProfile.Hl2, "VMF (hl2)");
		Assert.True(hl2.OuterMax.X <= TargetProfile.Hl2.WorldLimit);
		ShellGeometry sven = ShellGeometry.Compute(layout, options.WithTarget(MapTarget.Sven), TargetProfile.Sven, ".map (sven)");
		Assert.True(sven.OuterMax.X <= TargetProfile.Sven.WorldLimit);
	}

	[Fact]
	public void WorldLimit_XashAllowsLargerGeometryThanHl1()
	{
		MapLayout layout = TestHelpers.SimpleLayout(maxX: 200, maxZ: 10);
		var options = new MapOptions { Target = MapTarget.Xash };

		ShellGeometry shell = ShellGeometry.Compute(layout, options, TargetProfile.Xash, ".map (xash)");

		Assert.True(shell.OuterMax.X > TargetProfile.Hl1.WorldLimit);
		Assert.True(shell.OuterMax.X <= TargetProfile.Xash.WorldLimit);
	}

	[Fact]
	public void WorldLimit_MessageSuggestsSmallerScale()
	{
		MapLayout layout = TestHelpers.SimpleLayout(maxX: 200, maxZ: 10);
		var options = new MapOptions { Target = MapTarget.Hl1 };

		MapLimitException error = Assert.Throws<MapLimitException>(
			() => ShellGeometry.Compute(layout, options, TargetProfile.Hl1, ".map (hl1)"));

		Assert.Contains("try --scale 0.495", error.Message);
	}

	[Fact]
	public void RoadOnlyLayout_ExtendsShellToRoadWidth()
	{
		var road = new PlacedRoad(
			new OsmRoad(1, [1, 2], "residential", null, null, false, false, 8, null, false, null),
			[new Vec3(0, 0, 0), new Vec3(0, 0, 20)],
			8);
		var layout = new MapLayout([], [road], [], [], 0, 0, 0);
		var options = new MapOptions { Target = MapTarget.Hl1 };

		ShellGeometry shell = ShellGeometry.Compute(layout, options, TargetProfile.Hl1, ".map (hl1)");

		Assert.True(shell.HasBuildings);
		// Road runs 20 m north from the origin, so the shell must span it with padding and thickness.
		Assert.True(shell.OuterMin.Y <= -192);
		Assert.True(shell.OuterMax.Y >= 792);
		Assert.True(shell.OuterMax.Z >= 192);
	}

	[Fact]
	public void EmptyLayout_StillValidatesHugeScale()
	{
		// Empty layout is fixed-size and independent of scale, so even extreme scales pass.
		MapLayout layout = TestHelpers.Layout();
		var options = new MapOptions { Scale = 1000, Target = MapTarget.Hl1 };

		ShellGeometry shell = ShellGeometry.Compute(layout, options, TargetProfile.Hl1, ".map (hl1)");

		Assert.Equal(new Vec3(576, 576, 576), shell.OuterMax);
	}
}
