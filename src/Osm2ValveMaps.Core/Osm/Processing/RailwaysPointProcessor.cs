namespace Osm2ValveMaps.Core;

/// <summary>Mirrors Arnis <c>railways.rs</c> node handling: stops, crossings, switches and stop positions.</summary>
internal sealed class RailwaysPointProcessor : IOsmPointProcessor
{
	public string Name => "railways";

	public bool TryProcess(OsmPointProcessingContext context)
	{
		switch (context.Get("railway").ToLowerInvariant())
		{
			case "tram_stop" or "station" or "halt":
				return context.Match(OsmPointKind.TramStop, OsmLayer.Amenities);
			case "crossing" or "level_crossing" or "tram_level_crossing" or "tram_crossing":
				return context.Match(OsmPointKind.RailwayCrossing, OsmLayer.Nodes);
			case "switch":
				return context.Match(OsmPointKind.RailwaySwitch, OsmLayer.Nodes);
		}

		// A stop_position on a tram line is already a tram_stop; only rail/road stop positions
		// without a railway stop tag become the simple stop pole.
		if (context.Is("public_transport", "stop_position"))
			return context.Match(OsmPointKind.StopPosition, OsmLayer.Amenities);

		return false;
	}
}
