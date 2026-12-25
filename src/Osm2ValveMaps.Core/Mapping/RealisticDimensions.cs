namespace Osm2ValveMaps.Core;

/// <summary>
/// Real-world sizes (in metres) used when OSM data does not carry an explicit measurement
/// for a feature. Everything in the layout/export pipeline is metres first and scaled to
/// Hammer units by <see cref="MapOptions.UnitsPerMeter"/> afterwards, so every value here is
/// a physical size as built in real life, not an engine-unit guess.
/// </summary>
public static class RealisticDimensions
{
	/// <summary>Default height of a tree whose OSM node has no <c>height</c> tag: a mature street/park tree.</summary>
	public const double DefaultTreeHeightMeters = 10.0;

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
		"motorway" => 15.0,        // 2×2 lanes × 3.75 m
		"trunk" => 11.5,           // 2×2 lanes × 3.5 m, narrower median/shoulder allowance
		"primary" => 9.5,          // 2 lanes × 3.5 m + shoulders
		"secondary" => 7.5,        // 2 lanes × 3.5 m + kerbs
		"tertiary" => 7.0,         // 2 lanes × 3.25 m + kerbs
		"motorway_link" or "trunk_link" => 5.0,
		"primary_link" or "secondary_link" or "tertiary_link" => 4.0,
		"residential" => 6.5,      // typical urban residential carriageway (two 3.0–3.25 m lanes)
		"service" => 3.5,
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

	/// <summary>Resolves a tree's height in metres from its optional <c>height</c> tag, clamped to a physical range.</summary>
	public static double TreeHeightMeters(double? taggedHeight) =>
		double.IsFinite(taggedHeight ?? double.NaN)
			? Math.Clamp(taggedHeight!.Value, MinTreeHeightMeters, MaxTreeHeightMeters)
			: DefaultTreeHeightMeters;

	/// <summary>
	/// Trunk radius in metres for a tree of the given height. Scales with height
	/// (roughly 6 cm of trunk diameter per metre of height) between a 12 cm sapling
	/// trunk and a 90 cm veteran trunk, instead of one fixed thickness for every tree.
	/// </summary>
	public static double TreeTrunkRadiusMeters(double heightMeters) =>
		Math.Clamp(heightMeters * 0.032, 0.06, 0.45);

	/// <summary>
	/// Crown radius in metres at the widest canopy tier for a tree of the given height:
	/// a mature crown is roughly half the tree's height across, so the radius is about
	/// 27% of height (a 10 m tree carries a ~5.4 m crown), clamped to a physical range.
	/// </summary>
	public static double TreeCanopyRadiusMeters(double heightMeters) =>
		Math.Clamp(heightMeters * 0.27, 0.7, 6.5);

	/// <summary>Height of the bare trunk as a fraction of the tree's height.</summary>
	public const double TreeTrunkHeightFraction = 0.45;

	/// <summary>Radius of each canopy ring, as a fraction of <see cref="TreeCanopyRadiusMeters"/>.</summary>
	private static readonly double[] CanopyRadiusFractions = [1.0, 0.13];

	/// <summary>Height of each canopy ring, as a fraction of the tree's height.</summary>
	private static readonly double[] CanopyHeightFractions = [0.3, 1.0];

	/// <summary>Number of canopy tiers in a tree crown (rings minus one).</summary>
	public static int TreeCanopyTierCount => CanopyRadiusFractions.Length - 1;

	/// <summary>Brushes one tree costs in a brush format: the trunk plus one per canopy tier.</summary>
	public static int TreeBrushCount => 1 + TreeCanopyTierCount;

	/// <summary>
	/// One tier of a conifer-shaped crown: a frustum that tapers from <paramref name="BottomRadiusMeters"/>
	/// to <paramref name="TopRadiusMeters"/> between <paramref name="BottomMeters"/> and <paramref name="TopMeters"/>.
	/// </summary>
	public readonly record struct TreeCanopyTier(
		double BottomRadiusMeters,
		double TopRadiusMeters,
		double BottomMeters,
		double TopMeters)
	{
		public double HeightMeters => TopMeters - BottomMeters;
	}

	/// <summary>
	/// The canopy tiers of a tree of the given height, bottom to top. Every exporter that
	/// draws tree geometry uses this list, so the .map, the .obj and any future format agree
	/// on the crown shape; only the tier count and the ring radii live here. One tier is a
	/// plain cone, which reads as a tree and costs a single brush per crown.
	/// </summary>
	public static IReadOnlyList<TreeCanopyTier> TreeCanopyTiers(double treeHeightMeters)
	{
		double crownRadius = TreeCanopyRadiusMeters(treeHeightMeters);
		var tiers = new List<TreeCanopyTier>(CanopyRadiusFractions.Length - 1);
		for (int i = 0; i + 1 < CanopyRadiusFractions.Length; i++)
		{
			tiers.Add(new TreeCanopyTier(
				crownRadius * CanopyRadiusFractions[i],
				crownRadius * CanopyRadiusFractions[i + 1],
				treeHeightMeters * CanopyHeightFractions[i],
				treeHeightMeters * CanopyHeightFractions[i + 1]));
		}

		return tiers;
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
