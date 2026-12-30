namespace Osm2ValveMaps.Core;

/// <summary>Mirrors Arnis <c>tourisms.rs</c>: information boards, plus existing artwork mapping.</summary>
internal sealed class TourismPointProcessor : IOsmPointProcessor
{
	public string Name => "tourisms";

	public bool TryProcess(OsmPointProcessingContext context)
	{
		if (context.Is("tourism", "artwork"))
			return context.Match(OsmPointKind.Artwork, OsmLayer.Amenities, context.Get("artwork_type"));
		if (context.Is("tourism", "information"))
			return context.Match(OsmPointKind.InformationBoard, OsmLayer.Amenities, context.Get("information"));
		return false;
	}
}
