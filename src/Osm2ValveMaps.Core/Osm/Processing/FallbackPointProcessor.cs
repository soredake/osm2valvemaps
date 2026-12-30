namespace Osm2ValveMaps.Core;

/// <summary>Legacy catch-all: shop/office/amenity/tourism nodes that no family processor claimed.</summary>
internal sealed class FallbackPointProcessor : IOsmPointProcessor
{
	public string Name => "fallback";

	public bool TryProcess(OsmPointProcessingContext context)
	{
		if (context.Has("shop") || context.Has("office"))
			return context.Match(OsmPointKind.ShopSign, OsmLayer.Amenities);

		if (context.Has("amenity") || context.Has("tourism"))
			return context.Match(OsmPointKind.AmenityMarker, OsmLayer.Amenities);

		return false;
	}
}
