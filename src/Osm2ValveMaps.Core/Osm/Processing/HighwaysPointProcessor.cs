namespace Osm2ValveMaps.Core;

/// <summary>Mirrors Arnis <c>highways.rs</c> node handling: signals, crossings, signs, stops and street lamps.</summary>
internal sealed class HighwaysPointProcessor : IOsmPointProcessor
{
	public string Name => "highways";

	public bool TryProcess(OsmPointProcessingContext context)
	{
		switch (context.Get("highway").ToLowerInvariant())
		{
			case "traffic_signals":
				return context.Match(OsmPointKind.TrafficSignals, OsmLayer.Nodes);
			case "crossing":
				return context.Match(OsmPointKind.Crossing, OsmLayer.Nodes);
			case "give_way":
				return context.Match(OsmPointKind.GiveWay, OsmLayer.Nodes);
			case "stop":
				return context.Match(OsmPointKind.StopSign, OsmLayer.Nodes);
			case "bus_stop":
				return context.Match(OsmPointKind.BusStop, OsmLayer.Amenities);
			case "street_lamp":
				return context.Match(OsmPointKind.StreetLamp, OsmLayer.Nodes);
		}

		if (context.Is("public_transport", "platform"))
			return context.Match(OsmPointKind.BusStop, OsmLayer.Amenities);

		return false;
	}
}
