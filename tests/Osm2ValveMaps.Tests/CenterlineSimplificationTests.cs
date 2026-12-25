using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Tests;

/// <summary>Tests for the centreline simplification that cuts exported brush and plane counts.</summary>
public class CenterlineSimplificationTests
{
	private static Vec3 P(double x, double z) => new(x, 0, z);

	[Fact]
	public void StraightLine_KeepsOnlyItsEnds()
	{
		Vec3[] line = [P(0, 0), P(2, 0), P(4, 0), P(6, 0), P(8, 0)];
		Vec3[] simplified = MapExporter.SimplifyCenterline(line, 0.35);

		Assert.Equal(2, simplified.Length);
		Assert.Equal(P(0, 0), simplified[0]);
		Assert.Equal(P(8, 0), simplified[^1]);
	}

	[Fact]
	public void SharpCorner_IsKept()
	{
		Vec3[] corner = [P(0, 0), P(4, 0), P(4, 4)];
		Vec3[] simplified = MapExporter.SimplifyCenterline(corner, 0.35);

		Assert.Equal(3, simplified.Length);
		Assert.Equal(P(4, 0), simplified[1]);
	}

	[Fact]
	public void DuplicatePoints_DoNotSurvive()
	{
		Vec3[] withDuplicates = [P(0, 0), P(0, 0), P(4, 0), P(4, 0), P(4, 0), P(8, 0)];
		Vec3[] simplified = MapExporter.SimplifyCenterline(withDuplicates, 0.35);

		Assert.Equal([P(0, 0), P(8, 0)], simplified);
	}

	[Fact]
	public void ShortSegments_AreDroppedButTheEndStays()
	{
		// A 2 cm step would export as a brush with no width.
		Vec3[] tinyStep = [P(0, 0), P(0.02, 0), P(0.02, 4), P(0.04, 4)];
		Vec3[] simplified = MapExporter.SimplifyCenterline(tinyStep, 0.35);

		Assert.True(simplified.Length >= 2);
		Assert.Equal(P(0, 0), simplified[0]);
		Assert.Equal(P(0.04, 4), simplified[^1]);
		for (int i = 1; i < simplified.Length; i++)
			Assert.True(Vec3.DistanceXZ(simplified[i - 1], simplified[i]) > 0.02);
	}

	[Fact]
	public void ClosedRing_StaysClosed()
	{
		// Roundabout: the way repeats its first node at the end.
		Vec3[] ring = [P(0, 0), P(10, 0), P(10, 10), P(0, 10), P(0, 0)];
		Vec3[] simplified = MapExporter.SimplifyCenterline(ring, 0.35);

		Assert.Equal(simplified[0], simplified[^1]);
		Assert.Equal(5, simplified.Length);
	}

	[Fact]
	public void ToleranceForWidth_IsHalfTheWidthCappedAtThirtyFiveCentimetres()
	{
		// A 0.12 m rail and a 0.3 m fence must not wander; a 6.5 m road may straighten.
		Assert.Equal(0.06, MapExporter.CenterlineToleranceMeters(0.12), precision: 6);
		Assert.Equal(0.15, MapExporter.CenterlineToleranceMeters(0.3), precision: 6);
		Assert.Equal(0.35, MapExporter.CenterlineToleranceMeters(6.5), precision: 6);
		Assert.Equal(0.05, MapExporter.CenterlineToleranceMeters(0.02), precision: 6);
	}

	[Fact]
	public void SmallBend_SurvivesForAThinRibbonAndVanishesForARoad()
	{
		// A 0.2 m kink is real on a tram rail and noise on a carriageway.
		Vec3[] kink = [P(0, 0), P(5, 0.2), P(10, 0)];
		Assert.Equal(3, MapExporter.SimplifyCenterline(kink, MapExporter.CenterlineToleranceMeters(0.12)).Length);
		Assert.Equal(2, MapExporter.SimplifyCenterline(kink, MapExporter.CenterlineToleranceMeters(6.5)).Length);
	}
}
