namespace Osm2ValveMaps.Core;

/// <summary>Resolved vertical extent of a building in physical metres.</summary>
public readonly record struct BuildingVerticalExtent(double BottomMeters, double TopMeters)
{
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

	/// <summary>Resolve OSM total height and min_height into an ordered extrusion without changing valid dimensions.</summary>
	public static BuildingVerticalExtent Resolve(double heightMeters, double minHeightMeters)
	{
		double top = double.IsFinite(heightMeters) && heightMeters > 0 ? heightMeters : 3.0;
		double bottom = double.IsFinite(minHeightMeters) && minHeightMeters >= 0 && minHeightMeters < top ? minHeightMeters : 0;
		return new BuildingVerticalExtent(bottom, top);
	}
}
