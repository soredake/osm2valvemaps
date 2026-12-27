namespace Osm2ValveMaps.Core;

/// <summary>A point in exported top-down map coordinates (X east, Y north; values are scaled using the selected profile and multiplier).</summary>
public sealed record PreviewPoint(double X, double Y);

/// <summary>A placed building footprint split into convex polygons, in exported map units.</summary>
public sealed record PreviewBuilding(IReadOnlyList<IReadOnlyList<PreviewPoint>> Parts, double BottomUnits, double TopUnits);

/// <summary>A road centerline in exported map units.</summary>
public sealed record PreviewRoad(IReadOnlyList<PreviewPoint> Centerline, double WidthUnits);

/// <summary>A vegetation feature in exported map units (point or polygon).</summary>
public sealed record PreviewVegetation(PreviewPoint Position, IReadOnlyList<PreviewPoint>? Footprint, VegetationType Type = VegetationType.Tree);

/// <summary>A water body in exported map units: a polygon footprint or a linear waterway centreline.</summary>
public sealed record PreviewWaterBody(IReadOnlyList<PreviewPoint>? Footprint, IReadOnlyList<PreviewPoint>? Centerline, double WidthUnits, bool IsLinear);

/// <summary>A landuse or leisure ground polygon in exported map units.</summary>
public sealed record PreviewLanduse(IReadOnlyList<PreviewPoint> Footprint, string Landuse);

/// <summary>A railway or tram centreline in exported map units.</summary>
public sealed record PreviewRailway(IReadOnlyList<PreviewPoint> Centerline, double GaugeUnits);

/// <summary>A linear barrier in exported map units with its resolved height.</summary>
public sealed record PreviewBarrier(IReadOnlyList<PreviewPoint> Centerline, double HeightUnits);

/// <summary>A classified point feature (sign, stop, amenity, node, ...) in exported map units.</summary>
public sealed record PreviewPointFeature(PreviewPoint Position, OsmPointKind Kind, OsmLayer Layer);

/// <summary>An overhead power line in exported map units drawn at its suspension height.</summary>
public sealed record PreviewPowerLine(IReadOnlyList<PreviewPoint> Centerline, double HeightUnits);

/// <summary>A boundary line in exported map units.</summary>
public sealed record PreviewBoundary(IReadOnlyList<PreviewPoint> Centerline);

/// <summary>A public-transport route relation resolved to member way segments in exported map units.</summary>
public sealed record PreviewRoute(IReadOnlyList<IReadOnlyList<PreviewPoint>> Segments, string RouteType);

/// <summary>A turn-restriction marker at the via node in exported map units.</summary>
public sealed record PreviewRestriction(PreviewPoint Position);

/// <summary>An indoor passage centreline in exported map units.</summary>
public sealed record PreviewIndoorPassage(IReadOnlyList<PreviewPoint> Centerline, double WidthUnits);

/// <summary>An indoor area floor patch in exported map units at its level height.</summary>
public sealed record PreviewIndoorArea(IReadOnlyList<PreviewPoint> Footprint, double LevelUnits);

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
	double UnitsPerMeter,
	IReadOnlyList<PreviewWaterBody>? WaterBodies = null,
	IReadOnlyList<PreviewLanduse>? Landuse = null,
	IReadOnlyList<PreviewRailway>? Railways = null,
	IReadOnlyList<PreviewBarrier>? Barriers = null,
	IReadOnlyList<PreviewPointFeature>? PointFeatures = null,
	IReadOnlyList<PreviewPowerLine>? PowerLines = null,
	IReadOnlyList<PreviewBoundary>? Boundaries = null,
	IReadOnlyList<PreviewRoute>? Routes = null,
	IReadOnlyList<PreviewRestriction>? Restrictions = null,
	IReadOnlyList<PreviewIndoorPassage>? IndoorPassages = null,
	IReadOnlyList<PreviewIndoorArea>? IndoorAreas = null)
{
	public IReadOnlyList<PreviewWaterBody> WaterBodies { get; init; } = WaterBodies ?? Array.Empty<PreviewWaterBody>();
	public IReadOnlyList<PreviewLanduse> Landuse { get; init; } = Landuse ?? Array.Empty<PreviewLanduse>();
	public IReadOnlyList<PreviewRailway> Railways { get; init; } = Railways ?? Array.Empty<PreviewRailway>();
	public IReadOnlyList<PreviewBarrier> Barriers { get; init; } = Barriers ?? Array.Empty<PreviewBarrier>();
	public IReadOnlyList<PreviewPointFeature> PointFeatures { get; init; } = PointFeatures ?? Array.Empty<PreviewPointFeature>();
	public IReadOnlyList<PreviewPowerLine> PowerLines { get; init; } = PowerLines ?? Array.Empty<PreviewPowerLine>();
	public IReadOnlyList<PreviewBoundary> Boundaries { get; init; } = Boundaries ?? Array.Empty<PreviewBoundary>();
	public IReadOnlyList<PreviewRoute> Routes { get; init; } = Routes ?? Array.Empty<PreviewRoute>();
	public IReadOnlyList<PreviewRestriction> Restrictions { get; init; } = Restrictions ?? Array.Empty<PreviewRestriction>();
	public IReadOnlyList<PreviewIndoorPassage> IndoorPassages { get; init; } = IndoorPassages ?? Array.Empty<PreviewIndoorPassage>();
	public IReadOnlyList<PreviewIndoorArea> IndoorAreas { get; init; } = IndoorAreas ?? Array.Empty<PreviewIndoorArea>();

	internal static ConversionPreview Empty(TargetProfile profile, double unitsPerMeter)
	{
		const double inner = ShellGeometry.EmptyHalfExtent;
		const double outer = inner + ShellGeometry.Thickness;
		return new ConversionPreview(
			Array.Empty<PreviewBuilding>(),
			Array.Empty<PreviewRoad>(),
			Array.Empty<PreviewVegetation>(),
			new PreviewShell(false, -outer, outer, -outer, outer, -inner, inner, -inner, inner, 0, 0, 0, 0),
			profile.WorldLimit,
			unitsPerMeter);
	}
}
