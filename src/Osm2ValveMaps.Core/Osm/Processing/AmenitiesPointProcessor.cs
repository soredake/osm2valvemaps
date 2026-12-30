namespace Osm2ValveMaps.Core;

/// <summary>
/// Mirrors Arnis <c>amenities.rs</c> for point amenities: benches, bins, drinking water,
/// vending machines, ATMs, recycling containers, bicycle parking, shelters and fountains.
/// </summary>
internal sealed class AmenitiesPointProcessor : IOsmPointProcessor
{
	public string Name => "amenities";

	public bool TryProcess(OsmPointProcessingContext context)
	{
		switch (context.Get("amenity").ToLowerInvariant())
		{
			case "bench":
				return context.Match(OsmPointKind.Bench, OsmLayer.Amenities);
			case "cafe" or "restaurant" or "pub" or "bar" or "fast_food":
				return context.Match(OsmPointKind.Cafe, OsmLayer.Amenities);
			case "toilets":
				return context.Match(OsmPointKind.Toilets, OsmLayer.Amenities);
			case "waste_disposal" or "waste_basket":
				return context.Match(OsmPointKind.WasteBin, OsmLayer.Amenities);
			case "pharmacy" or "bureau_de_change":
				return context.Match(OsmPointKind.ShopSign, OsmLayer.Amenities);
			case "drinking_water":
				return context.Match(OsmPointKind.DrinkingWater, OsmLayer.Amenities);
			case "vending_machine":
				return context.Match(OsmPointKind.VendingMachine, OsmLayer.Amenities, context.Get("vending"));
			case "atm":
				return context.Match(OsmPointKind.Atm, OsmLayer.Amenities);
			case "recycling":
				return context.Match(OsmPointKind.RecyclingContainer, OsmLayer.Amenities, context.Get("recycling_type"));
			case "bicycle_parking":
				return context.Match(OsmPointKind.BicycleParking, OsmLayer.Amenities, context.Get("bicycle_parking"));
			case "fountain":
				return context.Match(OsmPointKind.Fountain, OsmLayer.Amenities);
			case "shelter":
				return context.Match(OsmPointKind.Shelter, OsmLayer.Amenities, context.Get("shelter_type"));
		}

		return false;
	}
}
