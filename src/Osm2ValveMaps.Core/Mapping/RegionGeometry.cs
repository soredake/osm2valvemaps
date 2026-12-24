namespace Osm2ValveMaps.Core;

/// <summary>Locates buildings in the source document for region cropping and tiling.</summary>
internal static class RegionGeometry
{
	private const double DegenerateArea = 1e-18;

	/// <summary>
	/// Returns the area-weighted ring centroid in WGS84 degrees. The centroid is used for region
	/// assignment so that a building is never split between map tiles.
	/// </summary>
	public static (double Lat, double Lon) GetCentroid(OsmMap map, OsmBuilding building)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentNullException.ThrowIfNull(building);
		return ComputeRingCentroid(map, building.NodeIds);
	}

	/// <summary>
	/// Returns the area-weighted ring centroid for a polygon defined by node IDs.
	/// </summary>
	public static (double Lat, double Lon) GetPolygonCentroid(OsmMap map, long[] nodeIds)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentNullException.ThrowIfNull(nodeIds);
		return ComputeRingCentroid(map, nodeIds);
	}

	/// <summary>
	/// Computes the polygon centroid from coordinates shifted by the first ring vertex.
	/// Raw lon/lat cross products cancel catastrophically for a small building at longitude
	/// -73: terms around 73·40·Δdeg are five orders larger than the ring area (~1e-9 deg²),
	/// so the unshifted formula can return a point hundreds of metres away and assign the
	/// building to the wrong tile. Shifted coordinates keep the area and centroid stable.
	/// </summary>
	private static (double Lat, double Lon) ComputeRingCentroid(OsmMap map, long[] nodeIds)
	{
		int count = nodeIds.Length;
		if (count == 0)
			return (map.Bounds.CenterLat, map.Bounds.CenterLon);

		double sumLat = 0;
		double sumLon = 0;
		int found = 0;
		double twiceArea = 0;
		double centroidLon = 0;
		double centroidLat = 0;
		double referenceLat = 0;
		double referenceLon = 0;
		bool hasReference = false;

		for (int i = 0; i < count; i++)
		{
			if (!map.Nodes.TryGetValue(nodeIds[i], out OsmNode? current)
				|| !map.Nodes.TryGetValue(nodeIds[(i + 1) % count], out OsmNode? next))
			{
				continue;
			}

			if (!hasReference)
			{
				referenceLat = current.Lat;
				referenceLon = current.Lon;
				hasReference = true;
			}

			double lon1 = current.Lon - referenceLon;
			double lat1 = current.Lat - referenceLat;
			double lon2 = next.Lon - referenceLon;
			double lat2 = next.Lat - referenceLat;

			sumLat += current.Lat;
			sumLon += current.Lon;
			found++;

			double cross = lon1 * lat2 - lon2 * lat1;
			twiceArea += cross;
			centroidLon += (lon1 + lon2) * cross;
			centroidLat += (lat1 + lat2) * cross;
		}

		if (found == 0)
			return (map.Bounds.CenterLat, map.Bounds.CenterLon);

		if (Math.Abs(twiceArea) <= DegenerateArea)
			return (sumLat / found, sumLon / found);

		return (
			referenceLat + centroidLat / (3 * twiceArea),
			referenceLon + centroidLon / (3 * twiceArea));
	}
}
