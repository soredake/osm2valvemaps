namespace Osm2ValveMaps.Core;

/// <summary>Mirrors the leisure-related part of Arnis <c>leisure.rs</c> for nodes: park signs.</summary>
internal sealed class LeisurePointProcessor : IOsmPointProcessor
{
	public string Name => "leisure";

	public bool TryProcess(OsmPointProcessingContext context)
	{
		if (context.Is("leisure", "park"))
			return context.Match(OsmPointKind.ParkSign, OsmLayer.Amenities);
		return false;
	}
}
