namespace Osm2ValveMaps.Core;

/// <summary>Resolved vertical extent of a building in physical metres.</summary>
public readonly record struct BuildingVerticalExtent(double BottomMeters, double TopMeters)
{
	/// <summary>Upper bound from OSM sanity checks (Arnis <c>height &gt; 10,000</c> is rejected).</summary>
	public const double MaxPlausibleHeightMeters = 10_000.0;

	/// <summary>Upper bound from OSM sanity checks (<c>building:levels &gt; 1,000</c> is rejected).</summary>
	public const double MaxPlausibleLevels = 1_000.0;

	/// <summary>Fallback floor-to-floor height in metres when no explicit tag exists.</summary>
	public const double DefaultFloorHeightMeters = 3.0;

	/// <summary>Default height for a building without height or building:levels, by its building=* kind.</summary>
	public static double DefaultHeightMeters(string? buildingKind)
	{
		return (buildingKind ?? string.Empty).Trim().ToLowerInvariant() switch
		{
			"apartments" or "residential" => 15.0,
			"house" or "detached" or "semidetached_house" or "terrace" => 7.0, // Reference: private house to ridge 7 m.
			"garage" or "garages" => 3.0,
			"industrial" or "warehouse" => 8.0,
			"retail" or "commercial" or "supermarket" => 6.0,
			"school" or "university" or "college" => 10.0,
			"church" or "cathedral" or "chapel" => 15.0,
			_ => 3.0,
		};
	}

	/// <summary>
	/// Floor-to-floor height for a building kind. Residential buildings use 3 m storeys,
	/// while commercial, industrial and institutional buildings use a taller 4 m cycle
	/// (the same split Arnis applies: 3 blocks for housing, 4 for other kinds).
	/// </summary>
	public static double FloorHeightMeters(string? buildingKind)
	{
		return (buildingKind ?? string.Empty).Trim().ToLowerInvariant() switch
		{
			"retail" or "commercial" or "supermarket" or "office" or "industrial" or "warehouse"
				or "school" or "university" or "college" or "hospital"
				or "church" or "cathedral" or "chapel" => 4.0,
			_ => DefaultFloorHeightMeters,
		};
	}

	/// <summary>Whether an OSM height value is physically plausible (positive, finite, under 10 km).</summary>
	public static bool IsPlausibleHeight(double value) =>
		double.IsFinite(value) && value > 0.0 && value <= MaxPlausibleHeightMeters;

	/// <summary>Whether an OSM levels value is plausible (positive, finite, at most 1,000 storeys).</summary>
	public static bool IsPlausibleLevels(double value) =>
		double.IsFinite(value) && value > 0.0 && value <= MaxPlausibleLevels;

	/// <summary>
	/// Resolves a building's height with the same priority as Arnis: an explicit
	/// <c>height</c> tag wins, then <c>building:levels</c> times the kind's floor
	/// height, then the per-kind default.
	/// </summary>
	public static double ResolveTaggedHeight(double? heightMeters, double? levels, string? buildingKind)
	{
		if (heightMeters is double height && IsPlausibleHeight(height))
			return height;
		if (levels is double storeys && IsPlausibleLevels(storeys))
			return storeys * FloorHeightMeters(buildingKind);
		return DefaultHeightMeters(buildingKind);
	}

	/// <summary>Resolve OSM total height and min_height into an ordered extrusion without changing valid dimensions.</summary>
	public static BuildingVerticalExtent Resolve(double heightMeters, double minHeightMeters)
	{
		double top = double.IsFinite(heightMeters) && heightMeters > 0 ? heightMeters : 3.0;
		double bottom = double.IsFinite(minHeightMeters) && minHeightMeters >= 0 && minHeightMeters < top ? minHeightMeters : 0;
		return new BuildingVerticalExtent(bottom, top);
	}
}
