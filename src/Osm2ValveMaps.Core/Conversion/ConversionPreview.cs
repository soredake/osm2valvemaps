namespace Osm2ValveMaps.Core;

/// <summary>A point in exported top-down map coordinates (X east, Y north; 1 unit at scale 1 = 1/30 m).</summary>
public sealed record PreviewPoint(double X, double Y);

/// <summary>A placed building footprint split into convex polygons, in exported map units.</summary>
public sealed record PreviewBuilding(IReadOnlyList<IReadOnlyList<PreviewPoint>> Parts, double BottomUnits, double TopUnits);

/// <summary>A road centerline in exported map units.</summary>
public sealed record PreviewRoad(IReadOnlyList<PreviewPoint> Centerline, double WidthUnits);

/// <summary>A vegetation feature in exported map units (point or polygon).</summary>
public sealed record PreviewVegetation(PreviewPoint Position, IReadOnlyList<PreviewPoint>? Footprint);

/// <summary>Shell, spawn, and light coordinates in exported top-down map units.</summary>
public sealed record PreviewShell(
	bool HasBuildings,
	double OuterMinX,
	double OuterMaxX,
	double OuterMinY,
	double OuterMaxY,
	double InnerMinX,
	double InnerMaxX,
	double InnerMinY,
	double InnerMaxY,
	double SpawnX,
	double SpawnY,
	double LightX,
	double LightY);

/// <summary>Read-only scene data used by previews; contains no UI framework types.</summary>
public sealed record ConversionPreview(
	IReadOnlyList<PreviewBuilding> Buildings,
	IReadOnlyList<PreviewRoad> Roads,
	IReadOnlyList<PreviewVegetation> Vegetation,
	PreviewShell Shell,
	double WorldLimit,
	double UnitsPerMeter)
{
	internal static ConversionPreview Empty(TargetProfile profile)
	{
		const double inner = ShellGeometry.EmptyHalfExtent;
		const double outer = inner + ShellGeometry.Thickness;
		return new ConversionPreview(
			Array.Empty<PreviewBuilding>(),
			Array.Empty<PreviewRoad>(),
			Array.Empty<PreviewVegetation>(),
			new PreviewShell(false, -outer, outer, -outer, outer, -inner, inner, -inner, inner, 0, 0, 0, 0),
			profile.WorldLimit,
			MapOptions.BaseUnitsPerMeter);
	}
}
