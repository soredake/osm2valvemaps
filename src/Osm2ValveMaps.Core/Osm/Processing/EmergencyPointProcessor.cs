namespace Osm2ValveMaps.Core;

/// <summary>Mirrors Arnis <c>emergency.rs</c>: fire hydrants.</summary>
internal sealed class EmergencyPointProcessor : IOsmPointProcessor
{
	public string Name => "emergency";

	public bool TryProcess(OsmPointProcessingContext context)
	{
		if (context.Is("emergency", "fire_hydrant"))
			return context.Match(OsmPointKind.FireHydrant, OsmLayer.Amenities);
		return false;
	}
}
