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

	/// <summary>
	/// Clips a geographic ring to the region rectangle with Sutherland–Hodgman half-plane
	/// clipping. Polygons that cross a tile edge are kept and cut at the edge instead of being
	/// dropped or dumped whole into one tile; a ring outside the rectangle clips to nothing.
	/// </summary>
	public static List<(double Lat, double Lon)> ClipRingToBounds(
		IReadOnlyList<(double Lat, double Lon)> ring,
		GeoBounds bounds)
	{
		ArgumentNullException.ThrowIfNull(ring);
		var output = new List<(double Lat, double Lon)>(ring);
		output = ClipHalfPlane(output, point => point.Lon >= bounds.MinLon, (a, b) => AtLon(a, b, bounds.MinLon));
		output = ClipHalfPlane(output, point => point.Lon <= bounds.MaxLon, (a, b) => AtLon(a, b, bounds.MaxLon));
		output = ClipHalfPlane(output, point => point.Lat >= bounds.MinLat, (a, b) => AtLat(a, b, bounds.MinLat));
		output = ClipHalfPlane(output, point => point.Lat <= bounds.MaxLat, (a, b) => AtLat(a, b, bounds.MaxLat));

		// Collapse duplicate vertices the clipping introduces at the rectangle corners.
		var cleaned = new List<(double Lat, double Lon)>(output.Count);
		foreach ((double lat, double lon) in output)
		{
			if (cleaned.Count == 0
				|| Math.Abs(cleaned[^1].Lat - lat) > 1e-12
				|| Math.Abs(cleaned[^1].Lon - lon) > 1e-12)
			{
				cleaned.Add((lat, lon));
			}
		}
		if (cleaned.Count > 1
			&& Math.Abs(cleaned[^1].Lat - cleaned[0].Lat) <= 1e-12
			&& Math.Abs(cleaned[^1].Lon - cleaned[0].Lon) <= 1e-12)
		{
			cleaned.RemoveAt(cleaned.Count - 1);
		}
		return cleaned;
	}

	private static List<(double Lat, double Lon)> ClipHalfPlane(
		List<(double Lat, double Lon)> input,
		Func<(double Lat, double Lon), bool> inside,
		Func<(double Lat, double Lon), (double Lat, double Lon), (double Lat, double Lon)> intersect)
	{
		var output = new List<(double Lat, double Lon)>(input.Count + 4);
		if (input.Count == 0)
			return output;
		for (int i = 0; i < input.Count; i++)
		{
			(double Lat, double Lon) current = input[i];
			(double Lat, double Lon) previous = input[(i + input.Count - 1) % input.Count];
			bool currentInside = inside(current);
			bool previousInside = inside(previous);
			if (currentInside)
			{
				if (!previousInside)
					output.Add(intersect(previous, current));
				output.Add(current);
			}
			else if (previousInside)
			{
				output.Add(intersect(previous, current));
			}
		}
		return output;
	}

	private static (double Lat, double Lon) AtLon((double Lat, double Lon) a, (double Lat, double Lon) b, double lon)
	{
		double span = b.Lon - a.Lon;
		if (Math.Abs(span) < 1e-18)
			return (a.Lat, lon);
		double t = Math.Clamp((lon - a.Lon) / span, 0, 1);
		return (a.Lat + (b.Lat - a.Lat) * t, lon);
	}

	private static (double Lat, double Lon) AtLat((double Lat, double Lon) a, (double Lat, double Lon) b, double lat)
	{
		double span = b.Lat - a.Lat;
		if (Math.Abs(span) < 1e-18)
			return (lat, a.Lon);
		double t = Math.Clamp((lat - a.Lat) / span, 0, 1);
		return (lat, a.Lon + (b.Lon - a.Lon) * t);
	}
}
