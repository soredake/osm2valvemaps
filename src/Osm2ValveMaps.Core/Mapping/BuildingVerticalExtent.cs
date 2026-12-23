namespace Osm2ValveMaps.Core;

/// <summary>Resolved vertical extent of a building in physical metres.</summary>
public readonly record struct BuildingVerticalExtent(double BottomMeters, double TopMeters)
{
	/// <summary>Resolve OSM total height and min_height into an ordered extrusion without changing valid dimensions.</summary>
	public static BuildingVerticalExtent Resolve(double heightMeters, double minHeightMeters)
	{
		double top = double.IsFinite(heightMeters) && heightMeters > 0 ? heightMeters : 3.0;
		double bottom = double.IsFinite(minHeightMeters) && minHeightMeters >= 0 && minHeightMeters < top ? minHeightMeters : 0;
		return new BuildingVerticalExtent(bottom, top);
	}
}
