namespace Osm2ValveMaps.Core;

/// <summary>Mirrors Arnis <c>street_furniture.rs</c>: picnic tables, huts and pavilions.</summary>
internal sealed class StreetFurniturePointProcessor : IOsmPointProcessor
{
	public string Name => "street_furniture";

	public bool TryProcess(OsmPointProcessingContext context)
	{
		if (context.Is("leisure", "picnic_table") || context.Is("amenity", "picnic_table") || context.Is("tourism", "picnic_site"))
			return context.Match(OsmPointKind.PicnicTable, OsmLayer.Amenities);

		if (context.Is("leisure", "pavilion") || context.Is("tourism", "alpine_hut") || context.Is("tourism", "wilderness_hut"))
			return context.Match(OsmPointKind.Shelter, OsmLayer.Amenities,
				context.Is("leisure", "pavilion") ? "pavilion" : context.Get("tourism"));

		string shelterType = context.Get("shelter_type").ToLowerInvariant();
		if (shelterType is "basic_hut" or "lean_to" or "pavilion" or "gazebo")
			return context.Match(OsmPointKind.Shelter, OsmLayer.Amenities, shelterType);

		return false;
	}
}
