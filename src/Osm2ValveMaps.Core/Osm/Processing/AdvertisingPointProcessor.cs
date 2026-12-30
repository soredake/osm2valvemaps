namespace Osm2ValveMaps.Core;

/// <summary>Mirrors Arnis <c>advertising.rs</c>: billboards, advertising columns, flags and poster boxes.</summary>
internal sealed class AdvertisingPointProcessor : IOsmPointProcessor
{
	public string Name => "advertising";

	public bool TryProcess(OsmPointProcessingContext context)
	{
		string advertising = context.Get("advertising").ToLowerInvariant();
		switch (advertising)
		{
			case "billboard" or "board" or "screen" or "totem":
				return context.Match(OsmPointKind.Billboard, OsmLayer.Amenities, advertising);
			case "column":
				return context.Match(OsmPointKind.AdvertisingColumn, OsmLayer.Amenities);
			case "poster_box" or "poster":
				return context.Match(OsmPointKind.PosterBox, OsmLayer.Amenities);
			case "flag":
				return context.Match(OsmPointKind.Flagpole, OsmLayer.Amenities);
		}

		if (context.Is("man_made", "flagpole"))
			return context.Match(OsmPointKind.Flagpole, OsmLayer.Amenities);

		return false;
	}
}
