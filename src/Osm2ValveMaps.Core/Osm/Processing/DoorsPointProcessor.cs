namespace Osm2ValveMaps.Core;

/// <summary>Mirrors Arnis <c>doors.rs</c>: a door at <c>door</c> or <c>entrance</c> nodes.</summary>
internal sealed class DoorsPointProcessor : IOsmPointProcessor
{
	public string Name => "doors";

	public bool TryProcess(OsmPointProcessingContext context)
	{
		if (context.Has("entrance"))
			return context.Match(OsmPointKind.Entrance, OsmLayer.IndoorMapping, context.Get("entrance"));
		if (context.Has("door"))
			return context.Match(OsmPointKind.Entrance, OsmLayer.IndoorMapping, context.Get("door"));
		return false;
	}
}
