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

		int count = building.NodeIds.Length;
		if (count == 0)
			return (map.Bounds.CenterLat, map.Bounds.CenterLon);

		double sumLat = 0;
		double sumLon = 0;
		int found = 0;
		double twiceArea = 0;
		double centroidLon = 0;
		double centroidLat = 0;

		for (int i = 0; i < count; i++)
		{
			if (!map.Nodes.TryGetValue(building.NodeIds[i], out OsmNode? current)
				|| !map.Nodes.TryGetValue(building.NodeIds[(i + 1) % count], out OsmNode? next))
			{
				continue;
			}

			sumLat += current.Lat;
			sumLon += current.Lon;
			found++;

			double cross = current.Lon * next.Lat - next.Lon * current.Lat;
			twiceArea += cross;
			centroidLon += (current.Lon + next.Lon) * cross;
			centroidLat += (current.Lat + next.Lat) * cross;
		}

		if (found == 0)
			return (map.Bounds.CenterLat, map.Bounds.CenterLon);

		if (Math.Abs(twiceArea) <= DegenerateArea)
			return (sumLat / found, sumLon / found);

		return (centroidLat / (3 * twiceArea), centroidLon / (3 * twiceArea));
	}

	/// <summary>
	/// Returns the area-weighted ring centroid for a polygon defined by node IDs.
	/// </summary>
	public static (double Lat, double Lon) GetPolygonCentroid(OsmMap map, long[] nodeIds)
	{
		ArgumentNullException.ThrowIfNull(map);
		ArgumentNullException.ThrowIfNull(nodeIds);

		int count = nodeIds.Length;
		if (count == 0)
			return (map.Bounds.CenterLat, map.Bounds.CenterLon);

		double sumLat = 0;
		double sumLon = 0;
		int found = 0;
		double twiceArea = 0;
		double centroidLon = 0;
		double centroidLat = 0;

		for (int i = 0; i < count; i++)
		{
			if (!map.Nodes.TryGetValue(nodeIds[i], out OsmNode? current)
				|| !map.Nodes.TryGetValue(nodeIds[(i + 1) % count], out OsmNode? next))
			{
				continue;
			}

			sumLat += current.Lat;
			sumLon += current.Lon;
			found++;

			double cross = current.Lon * next.Lat - next.Lon * current.Lat;
			twiceArea += cross;
			centroidLon += (current.Lon + next.Lon) * cross;
			centroidLat += (current.Lat + next.Lat) * cross;
		}

		if (found == 0)
			return (map.Bounds.CenterLat, map.Bounds.CenterLon);

		if (Math.Abs(twiceArea) <= DegenerateArea)
			return (sumLat / found, sumLon / found);

		return (centroidLat / (3 * twiceArea), centroidLon / (3 * twiceArea));
	}
}
