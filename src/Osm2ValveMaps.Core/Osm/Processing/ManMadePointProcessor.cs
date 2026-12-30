namespace Osm2ValveMaps.Core;

/// <summary>Mirrors Arnis <c>man_made.rs</c>: masts, chimneys, water towers, silos, tanks, wells, lighthouses and cranes.</summary>
internal sealed class ManMadePointProcessor : IOsmPointProcessor
{
	public string Name => "man_made";

	public bool TryProcess(OsmPointProcessingContext context)
	{
		switch (context.Get("man_made").ToLowerInvariant())
		{
			case "mast" or "antenna":
				return context.Match(OsmPointKind.Mast, OsmLayer.Amenities, context.Get("tower:type"));
			case "tower":
				return context.Match(OsmPointKind.Mast, OsmLayer.Amenities, context.Get("tower:type"));
			case "chimney":
				return context.Match(OsmPointKind.Chimney, OsmLayer.Amenities);
			case "water_tower":
				return context.Match(OsmPointKind.WaterTower, OsmLayer.Amenities);
			case "silo":
				return context.Match(OsmPointKind.Silo, OsmLayer.Amenities);
			case "storage_tank":
				return context.Match(OsmPointKind.StorageTank, OsmLayer.Amenities, context.Get("content"));
			case "water_well":
				return context.Match(OsmPointKind.WaterWell, OsmLayer.Amenities);
			case "lighthouse":
				return context.Match(OsmPointKind.Lighthouse, OsmLayer.Amenities);
			case "crane":
				return context.Match(OsmPointKind.Crane, OsmLayer.Amenities, context.Get("crane:type"));
		}

		return false;
	}
}
