namespace Osm2ValveMaps.Core;

/// <summary>
/// Real-world sizes (in metres) used when OSM data does not carry an explicit measurement
/// for a feature. Everything in the layout/export pipeline is metres first and scaled to
/// Hammer units by <see cref="MapOptions.UnitsPerMeter"/> afterwards, so every value here is
/// a physical size as built in real life, not an engine-unit guess. Source world geometry
/// uses 52.49 HU/m (1 foot = 16 hu); GoldSrc profiles apply the reference's ×0.75 factor.
/// </summary>
public static class RealisticDimensions
{
	/// <summary>Default height of a tree whose OSM node has no <c>height</c> tag: a mature deciduous street/park tree (reference: 12 m).</summary>
	public const double DefaultTreeHeightMeters = 12.0;

	/// <summary>Lower bound used for a resolved tree height (saplings).</summary>
	public const double MinTreeHeightMeters = 1.0;

	/// <summary>Upper bound used for a resolved tree height (the tallest temperate street trees).</summary>
	public const double MaxTreeHeightMeters = 40.0;

	/// <summary>
	/// Width of one traffic lane for a highway type, in metres. Arterials use the
	/// 3.5–3.75 m lanes of motorway/primary-road standards; local streets get narrower
	/// 3.0 m lanes. Used when a road has <c>lanes</c> but no explicit <c>width</c> tag.
	/// </summary>
	public static double LaneWidthMeters(string highwayType) => highwayType switch
	{
		"motorway" or "trunk" => 3.75,
		"primary" or "secondary" => 3.5,
		"tertiary" => 3.25,
		_ => 3.0
	};

	/// <summary>
	/// Carriageway/path width in metres for a highway type with neither <c>width</c> nor
	/// <c>lanes</c> tags: two lanes of <see cref="LaneWidthMeters"/> for two-way roads,
	/// four lanes for a default motorway (2×2), plus a margin for shoulders/kerbs.
	/// </summary>
	public static double DefaultRoadWidthMeters(string highwayType) => highwayType switch
	{
		"motorway" => 11.0,        // Arnis default: 11 m
		"trunk" => 11.0,           // Arnis default: 11 m
		"primary" => 8.0,          // Arnis default: 8 m
		"secondary" => 7.0,        // Arnis default: 7 m
		"tertiary" => 6.5,         // Arnis default: 6.5 m
		"motorway_link" or "trunk_link" => 5.0,
		"primary_link" or "secondary_link" or "tertiary_link" => 4.0,
		"residential" => 5.0,      // Arnis default: 5 m
		"service" => 5.0,          // Arnis default: 5 m
		"unclassified" or "road" => 6.0,
		"footway" => 2.5,
		"cycleway" => 2.0,
		"path" => 1.8,
		"pedestrian" => 4.0,
		"steps" => 2.0,
		"track" => 3.5,
		"bridleway" => 2.5,
		_ => 5.0
	};

	/// <summary>Largest plausible <c>width</c> tag (metres); absurd values are ignored.</summary>
	public const double MaxReasonableRoadWidthMeters = 100.0;

	/// <summary>Highest lane count honoured when deriving a width from <c>lanes</c>.</summary>
	public const int MaxLanesForRoadWidth = 8;

	/// <summary>
	/// Resolves a road's carriageway width from a plausible explicit <c>width</c> tag, then
	/// <c>lanes × LaneWidthMeters</c> (clamped to <see cref="MaxLanesForRoadWidth"/>),
	/// then <see cref="DefaultRoadWidthMeters"/>.
	/// </summary>
	public static double ResolveRoadWidth(string highwayType, double? taggedWidthMeters, int? lanes)
	{
		if (taggedWidthMeters is > 0 and <= MaxReasonableRoadWidthMeters)
			return taggedWidthMeters.Value;

		if (lanes is > 0 and <= 100 && UsesLanes(highwayType))
		{
			int clamped = Math.Clamp(lanes.Value, 1, MaxLanesForRoadWidth);
			return clamped * LaneWidthMeters(highwayType);
		}

		return DefaultRoadWidthMeters(highwayType);
	}

	private static bool UsesLanes(string highwayType) => highwayType.ToLowerInvariant() switch
	{
		"footway" or "cycleway" or "path" or "steps" or "pedestrian" or "bridleway" or "corridor" => false,
		_ => true
	};

	/// <summary>Width of one sidewalk strip beside an urban road, in metres.</summary>
	public const double SidewalkWidthMeters = 2.0;

	/// <summary>Sidewalk width by road class: wider footways beside busy streets.</summary>
	public static double SidewalkWidthFor(string highwayType) => highwayType.ToLowerInvariant() switch
	{
		"motorway" or "trunk" or "primary" => 3.0,
		"secondary" or "tertiary" => 2.5,
		"residential" or "unclassified" or "living_street" or "road" => 2.0,
		"service" => 1.5,
		_ => SidewalkWidthMeters
	};

	/// <summary>Vertical offset applied to each OSM <c>layer</c> step for roads and bridges.</summary>
	/// <summary>Height applied to an embankment=yes or cutting=yes road when height=* is absent.</summary>
	public const double DefaultEmbankmentHeightMeters = 1.0;

	public const double RoadVerticalOffsetPerLayerMeters = 4.0;
	public const double TunnelRoadSurfaceDepthMeters = -2.0;

	/// <summary>Minimum deck-to-ground clearance under a road bridge without an explicit layer, in metres.</summary>
	public const double BridgeClearanceMeters = 5.5;

	/// <summary>Minimum deck clearance for a railway bridge, in metres.</summary>
	public const double RailwayBridgeClearanceMeters = 7.5;

	/// <summary>Headroom above a road surface inside a tunnel, in metres (Arnis uses 5 m).</summary>
	public const double TunnelHeadroomMeters = 5.0;

	/// <summary>Top of the carriageway above ground level before OSM layer/bridge adjustment, in metres.</summary>
	public const double RoadSurfaceHeightMeters = 0.1;

	/// <summary>Thickness of a road slab from surface to underside, in metres.</summary>
	public const double RoadThicknessMeters = 0.2;

	/// <summary>Underside of a road slab in metres; always derived from the surface height.</summary>
	public const double RoadBottomHeightMeters = RoadSurfaceHeightMeters - RoadThicknessMeters;

	/// <summary>Kerb height: the sidewalk surface sits this far above the carriageway, in metres.</summary>
	public const double CurbHeightMeters = 0.15;

	/// <summary>Resolves a curb height from an OSM <c>kerb=*</c> tag; defaults to the standard curb.</summary>
	public static double CurbHeightFor(string? kerb) => kerb?.ToLowerInvariant() switch
	{
		"flush" or "no" => 0.02,
		"lowered" => 0.05,
		"raised" => 0.18,
		_ => CurbHeightMeters,
	};

	/// <summary>Sidewalk surface height above zero ground for the given curb height.</summary>
	public static double SidewalkSurfaceFor(string? kerb) => RoadSurfaceHeightMeters + CurbHeightFor(kerb);

	/// <summary>Top of a sidewalk above ground level, in metres; derived from the road, never independent.</summary>
	public const double SidewalkSurfaceHeightMeters = RoadSurfaceHeightMeters + CurbHeightMeters;

	/// <summary>
	/// Whether a road class gets sidewalks when the way has no <c>sidewalk</c> tag.
	/// Urban street classes do; motorways, paths, cycleways, tracks and steps do not.
	/// </summary>
	public static bool DefaultSidewalk(string highwayType) => highwayType.ToLowerInvariant() switch
	{
		"residential" or "unclassified" or "living_street" or "service" => true,
		"primary" or "secondary" or "tertiary" or "road" => true,
		"primary_link" or "secondary_link" or "tertiary_link" => true,
		_ => false
	};

	/// <summary>Resolves a tree's height in metres from its optional <c>height</c> tag, clamped to a physical range.</summary>
	public static double TreeHeightMeters(double? taggedHeight) =>
		double.IsFinite(taggedHeight ?? double.NaN)
			? Math.Clamp(taggedHeight!.Value, MinTreeHeightMeters, MaxTreeHeightMeters)
			: DefaultTreeHeightMeters;

	/// <summary>
	/// Trunk radius in metres for a tree of the given height. Scales with height
	/// (reference: 0.4 m trunk diameter for a typical 12 m deciduous tree, i.e. ~3.4 cm
	/// diameter per metre) between a 10 cm sapling trunk and a 90 cm veteran trunk.
	/// </summary>
	public static double TreeTrunkRadiusMeters(double heightMeters) =>
		Math.Clamp(heightMeters * 0.017, 0.05, 0.45);

	/// <summary>
	/// Crown radius in metres at the widest canopy tier for a tree of the given height:
	/// reference gives 6 m crown diameter for a typical 12 m tree, so the radius is 25%
	/// of height (a 12 m tree carries a 3 m / 6 m crown), clamped to a physical range.
	/// </summary>
	public static double TreeCanopyRadiusMeters(double heightMeters) =>
		Math.Clamp(heightMeters * 0.25, 0.7, 6.5);

	/// <summary>Height of the bare trunk as a fraction of the tree's height.</summary>
	public const double TreeTrunkHeightFraction = 0.45;

	/// <summary>Height where the crown starts, as a fraction of the tree's height.</summary>
	public const double TreeCrownBottomFraction = 0.3;

	/// <summary>Radius of the crown top, as a fraction of its widest radius.</summary>
	public const double TreeCrownTopRadiusFraction = 0.13;

	/// <summary>Brushes and OBJ solids one tree costs: the trunk plus the crown.</summary>
	public const int TreeBrushCount = 2;

	/// <summary>
	/// The conifer-shaped crown every exporter draws: a frustum that tapers from
	/// <paramref name="BottomRadiusMeters"/> to <paramref name="TopRadiusMeters"/> between
	/// <paramref name="BottomMeters"/> and <paramref name="TopMeters"/>.
	/// </summary>
	public readonly record struct TreeCrown(
		double BottomRadiusMeters,
		double TopRadiusMeters,
		double BottomMeters,
		double TopMeters)
	{
		public double HeightMeters => TopMeters - BottomMeters;
	}

	/// <summary>The one crown shape shared by the MAP and OBJ exporters.</summary>
	public static TreeCrown TreeCrownFor(double treeHeightMeters)
	{
		double crownRadius = TreeCanopyRadiusMeters(treeHeightMeters);
		return new TreeCrown(
			crownRadius,
			crownRadius * TreeCrownTopRadiusFraction,
			treeHeightMeters * TreeCrownBottomFraction,
			treeHeightMeters);
	}

	/// <summary>
	/// Ballast/track-slab width in metres under a single track. Street tram and subway
	/// tracks sit on a narrow slab barely wider than the rails, while open-line rail
	/// needs a real ballast prism with shoulders.
	/// </summary>
	public static double RailwayBallastWidthMeters(double gaugeMeters, string? railwayType) =>
		gaugeMeters + (railwayType?.ToLowerInvariant() switch
		{
			"tram" or "subway" or "light_rail" => 1.2,
			"rail" or "narrow_gauge" or "monorail" or "funicular" => 2.8,
			_ => 1.6
		});
}
