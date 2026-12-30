namespace Osm2ValveMaps.Core;

/// <summary>Mirrors Arnis <c>historic.rs</c>: memorials/monuments, wayside crosses and shrines, obelisks and pyramids.</summary>
internal sealed class HistoricPointProcessor : IOsmPointProcessor
{
	public string Name => "historic";

	public bool TryProcess(OsmPointProcessingContext context)
	{
		string historic = context.Get("historic").ToLowerInvariant();
		switch (historic)
		{
			case "memorial" or "monument":
				return context.Match(OsmPointKind.Memorial, OsmLayer.Amenities,
					context.Has("memorial") ? context.Get("memorial") : historic);
			case "wayside_cross":
				return context.Match(OsmPointKind.WaysideCross, OsmLayer.Amenities);
			case "wayside_shrine":
				return context.Match(OsmPointKind.WaysideShrine, OsmLayer.Amenities);
			case "pyramid":
				return context.Match(OsmPointKind.Pyramid, OsmLayer.Amenities);
			case "obelisk":
				return context.Match(OsmPointKind.Memorial, OsmLayer.Amenities, "obelisk");
		}

		string manMade = context.Get("man_made").ToLowerInvariant();
		if (manMade == "pyramid")
			return context.Match(OsmPointKind.Pyramid, OsmLayer.Amenities);
		if (manMade == "obelisk")
			return context.Match(OsmPointKind.Memorial, OsmLayer.Amenities, "obelisk");
		if (manMade == "summit_cross" || (manMade == "cross" && context.Is("natural", "peak")))
			return context.Match(OsmPointKind.SummitCross, OsmLayer.Amenities);
		if (manMade == "cross")
			return context.Match(OsmPointKind.WaysideCross, OsmLayer.Amenities);

		return false;
	}
}
