using System.Text.Json;

namespace Osm2ValveMaps.Core;

/// <summary>
/// A single building feature extracted from Overture Maps (GeoJSON or GeoJSONSeq).
/// Heights and floor counts follow the Overture Buildings schema.
/// </summary>
public sealed record OvertureBuildingRecord(
	string? Id,
	double? HeightMeters,
	double? MinHeightMeters,
	double? NumFloors,
	double? MinFloor,
	string? Subtype,
	IReadOnlyList<(double Lon, double Lat)>? Coordinates,
	IReadOnlyList<IReadOnlyList<(double Lon, double Lat)>>? InnerRings = null);

/// <summary>
/// Merges Overture Maps building height and level data into OSM buildings using the same
/// precedence rules as Arnis: explicit OSM <c>height</c>/<c>building:levels</c> win, and
/// Overture only fills gaps. Optionally adds Overture footprints that are absent from OSM.
/// </summary>
public static class OvertureBuildingEnricher
{
	public const string OvertureHeightSourceTag = "arnis:height_source";
	public const string OvertureHeightSourceValue = "overture_maps";

	/// <summary>Maximum centroid distance in degrees (~55 m) for matching an OSM building to an Overture record.</summary>
	private const double MatchToleranceDegrees = 0.0005;

	/// <summary>Grid cell size in degrees for spatial indexing (~111 m).</summary>
	private const double GridCellSizeDegrees = 0.001;

	/// <summary>Maximum number of grid cells one footprint's bounding box may be indexed into.</summary>
	private const int MaxBoundingBoxCells = 64;

	/// <summary>
	/// Parses Overture Maps GeoJSON or GeoJSONSeq (one JSON object per line) into Overture building records.
	/// </summary>
	public static List<OvertureBuildingRecord> ParseOvertureGeoJson(string content)
	{
		ArgumentNullException.ThrowIfNull(content);
		var records = new List<OvertureBuildingRecord>();

		if (string.IsNullOrWhiteSpace(content))
			return records;

		string trimmed = content.TrimStart();
		if (trimmed.StartsWith('{') && trimmed.Contains("\"features\"", StringComparison.OrdinalIgnoreCase))
		{
			// Standard GeoJSON FeatureCollection
			try
			{
				using var doc = JsonDocument.Parse(content);
				if (doc.RootElement.TryGetProperty("features", out JsonElement featuresEl) && featuresEl.ValueKind == JsonValueKind.Array)
				{
					foreach (JsonElement feature in featuresEl.EnumerateArray())
					{
						if (TryParseFeature(feature, out OvertureBuildingRecord? record) && record is not null)
							records.Add(record);
					}
				}
			}
			catch (JsonException)
			{
				// Ignore malformed GeoJSON
			}
		}
		else
		{
			// GeoJSONSeq or line-delimited JSON
			using var reader = new StringReader(content);
			string? line;
			while ((line = reader.ReadLine()) is not null)
			{
				if (string.IsNullOrWhiteSpace(line))
					continue;

				try
				{
					using var doc = JsonDocument.Parse(line);
					if (TryParseFeature(doc.RootElement, out OvertureBuildingRecord? record) && record is not null)
						records.Add(record);
				}
				catch (JsonException)
				{
					// Skip unparseable lines
				}
			}
		}

		return records;
	}

	private static bool TryParseFeature(JsonElement element, out OvertureBuildingRecord? record)
	{
		record = null;
		if (element.ValueKind != JsonValueKind.Object)
			return false;

		string? id = null;
		if (element.TryGetProperty("id", out JsonElement idEl))
			id = idEl.ValueKind == JsonValueKind.String ? idEl.GetString() : idEl.ToString();

		JsonElement properties = default;
		if (element.TryGetProperty("properties", out JsonElement propEl) && propEl.ValueKind == JsonValueKind.Object)
			properties = propEl;

		double? height = null;
		double? minHeight = null;
		double? numFloors = null;
		double? minFloor = null;
		string? subtype = null;

		if (properties.ValueKind == JsonValueKind.Object)
		{
			if (properties.TryGetProperty("height", out JsonElement hEl) && hEl.TryGetDouble(out double h) && BuildingVerticalExtent.IsPlausibleHeight(h))
				height = h;

			if (properties.TryGetProperty("min_height", out JsonElement mhEl) && mhEl.TryGetDouble(out double mh) && double.IsFinite(mh) && mh >= 0)
				minHeight = mh;

			if (properties.TryGetProperty("num_floors", out JsonElement nfEl) && nfEl.TryGetDouble(out double nf) && BuildingVerticalExtent.IsPlausibleLevels(nf))
				numFloors = nf;

			if (properties.TryGetProperty("min_floor", out JsonElement mfEl) && mfEl.TryGetDouble(out double mf) && double.IsFinite(mf) && mf >= 0)
				minFloor = mf;

			if (properties.TryGetProperty("subtype", out JsonElement subEl) && subEl.ValueKind == JsonValueKind.String)
				subtype = subEl.GetString();
			else if (properties.TryGetProperty("class", out JsonElement clsEl) && clsEl.ValueKind == JsonValueKind.String)
				subtype = clsEl.GetString();
		}

		// Parse Polygon geometry (outer ring + optional holes)
		List<(double Lon, double Lat)>? coordinates = null;
		var innerRings = new List<IReadOnlyList<(double Lon, double Lat)>>();

		if (element.TryGetProperty("geometry", out JsonElement geomEl) && geomEl.ValueKind == JsonValueKind.Object)
		{
			if (geomEl.TryGetProperty("type", out JsonElement typeEl) && typeEl.ValueKind == JsonValueKind.String)
			{
				string? geomType = typeEl.GetString();
				if (string.Equals(geomType, "Polygon", StringComparison.OrdinalIgnoreCase)
					&& geomEl.TryGetProperty("coordinates", out JsonElement coordsEl)
					&& coordsEl.ValueKind == JsonValueKind.Array)
				{
					int ringIndex = 0;
					foreach (JsonElement ringEl in coordsEl.EnumerateArray())
					{
						List<(double Lon, double Lat)>? ring = ParseRing(ringEl);
						if (ring is null)
							continue;

						if (ringIndex == 0)
							coordinates = ring;
						else
							innerRings.Add(ring);
						ringIndex++;
					}
				}
			}
		}

		record = new OvertureBuildingRecord(
			id,
			height,
			minHeight,
			numFloors,
			minFloor,
			subtype,
			coordinates,
			innerRings.Count > 0 ? innerRings : null);
		return true;
	}

	private static List<(double Lon, double Lat)>? ParseRing(JsonElement ringEl)
	{
		if (ringEl.ValueKind != JsonValueKind.Array)
			return null;

		var points = new List<(double Lon, double Lat)>();
		foreach (JsonElement pt in ringEl.EnumerateArray())
		{
			if (pt.ValueKind != JsonValueKind.Array || pt.GetArrayLength() < 2)
				continue;

			double lon = pt[0].GetDouble();
			double lat = pt[1].GetDouble();
			if (!double.IsFinite(lon) || !double.IsFinite(lat))
				continue;
			if (lat < -90 || lat > 90 || lon < -180 || lon > 180)
				continue;

			// Collapse consecutive duplicate points.
			if (points.Count == 0 || points[^1] != (lon, lat))
				points.Add((lon, lat));
		}

		// GeoJSON rings repeat the first point at the end; store open rings.
		if (points.Count > 1 && points[0] == points[^1])
			points.RemoveAt(points.Count - 1);

		return points.Count >= 3 ? points : null;
	}

	private sealed class IndexedRecord
	{
		public IndexedRecord(int index, OvertureBuildingRecord record, GeoBounds bounds, double centroidLat, double centroidLon)
		{
			Index = index;
			Record = record;
			Bounds = bounds;
			CentroidLat = centroidLat;
			CentroidLon = centroidLon;
		}

		public int Index { get; }
		public OvertureBuildingRecord Record { get; }
		public GeoBounds Bounds { get; }
		public double CentroidLat { get; }
		public double CentroidLon { get; }
	}

	/// <summary>
	/// Enriches OSM buildings with Overture Maps building heights and levels and, when
	/// <paramref name="addMissingFootprints"/> is true, adds Overture footprints that are
	/// absent from OSM (matching Arnis's use of Overture for sparse areas).
	/// </summary>
	public static OsmMap EnrichMap(
		OsmMap sourceMap,
		IReadOnlyList<OvertureBuildingRecord> overtureRecords,
		bool addMissingFootprints = false)
	{
		ArgumentNullException.ThrowIfNull(sourceMap);
		ArgumentNullException.ThrowIfNull(overtureRecords);

		if (overtureRecords.Count == 0)
			return sourceMap;

		// Index Overture records with valid polygon geometry by bounding-box grid cells.
		var indexedRecords = new List<IndexedRecord>();
		var grid = new Dictionary<(int X, int Y), List<IndexedRecord>>();
		foreach (OvertureBuildingRecord rec in overtureRecords)
		{
			if (rec.Coordinates is not { Count: >= 3 } coords)
				continue;

			double minLat = double.MaxValue, maxLat = double.MinValue;
			double minLon = double.MaxValue, maxLon = double.MinValue;
			double sumLat = 0, sumLon = 0;
			foreach (var (lon, lat) in coords)
			{
				if (lat < minLat) minLat = lat;
				if (lat > maxLat) maxLat = lat;
				if (lon < minLon) minLon = lon;
				if (lon > maxLon) maxLon = lon;
				sumLat += lat;
				sumLon += lon;
			}

			double centroidLat = sumLat / coords.Count;
			double centroidLon = sumLon / coords.Count;
			var indexed = new IndexedRecord(indexedRecords.Count, rec, new GeoBounds(minLat, maxLat, minLon, maxLon), centroidLat, centroidLon);
			indexedRecords.Add(indexed);
			IndexBoundingBox(grid, indexed);
		}

		if (indexedRecords.Count == 0)
			return sourceMap;

		// Index OSM building centroids for matching and reverse checks.
		var osmCentroidGrid = new Dictionary<(int X, int Y), List<(long Id, double Lat, double Lon)>>();
		var buildingCentroids = new Dictionary<long, (double Lat, double Lon)>(sourceMap.Buildings.Count);
		foreach (OsmBuilding building in sourceMap.Buildings)
		{
			if (!TryBuildingCentroid(sourceMap, building, out double lat, out double lon))
				continue;
			buildingCentroids[building.Id] = (lat, lon);
			AddToGrid(osmCentroidGrid, lat, lon, (building.Id, lat, lon));
		}

		var nodes = new Dictionary<long, OsmNode>(sourceMap.Nodes);
		long nextNodeId = -1;
		while (nodes.ContainsKey(nextNodeId))
			nextNodeId--;

		long nextBuildingId = -1;
		var usedBuildingIds = new HashSet<long>();
		foreach (OsmBuilding building in sourceMap.Buildings)
			usedBuildingIds.Add(building.Id);
		foreach (OsmWay way in sourceMap.Ways)
			usedBuildingIds.Add(way.Id);

		var updatedBuildings = new List<OsmBuilding>(sourceMap.Buildings.Count);
		var matchedRecordIndices = new HashSet<int>();
		int addedCount = 0;

		foreach (OsmBuilding building in sourceMap.Buildings)
		{
			if (!buildingCentroids.TryGetValue(building.Id, out (double Lat, double Lon) centroid))
			{
				updatedBuildings.Add(building);
				continue;
			}

			IndexedRecord? best = FindBestMatch(indexedRecords, grid, centroid.Lat, centroid.Lon);
			if (best is null)
			{
				updatedBuildings.Add(building);
				continue;
			}

			// Always mark the record as matched so footprint addition cannot duplicate it,
			// even when explicit OSM tags mean the building itself is left untouched.
			matchedRecordIndices.Add(best.Index);

			// An OSM building with explicit height and levels needs no Overture fallback.
			if (building.HasExplicitHeight && building.HasExplicitLevels)
			{
				updatedBuildings.Add(building);
				continue;
			}

			updatedBuildings.Add(ApplyOvertureData(building, best.Record));
		}

		if (addMissingFootprints)
		{
			foreach (IndexedRecord indexed in indexedRecords)
			{
				if (matchedRecordIndices.Contains(indexed.Index))
					continue;

				// Skip if an OSM building already sits inside this footprint or within tolerance.
				bool hasOsmMatch = false;
				foreach (var (_, oLat, oLon) in QueryGrid(osmCentroidGrid, indexed.CentroidLat, indexed.CentroidLon))
				{
					double dLat = oLat - indexed.CentroidLat;
					double dLon = oLon - indexed.CentroidLon;
					if (dLat * dLat + dLon * dLon < MatchToleranceDegrees * MatchToleranceDegrees
						|| PointInRing(oLon, oLat, indexed.Record.Coordinates!))
					{
						hasOsmMatch = true;
						break;
					}
				}

				if (hasOsmMatch)
					continue;

				OsmBuilding? added = CreateBuildingFromOverture(indexed.Record, nodes, ref nextNodeId, usedBuildingIds, ref nextBuildingId);
				if (added is not null)
				{
					updatedBuildings.Add(added);
					addedCount++;
				}
			}
		}

		if (addedCount == 0 && updatedBuildings.Count == sourceMap.Buildings.Count)
		{
			// Check whether any building actually changed.
			bool anyChanged = false;
			for (int i = 0; i < updatedBuildings.Count; i++)
			{
				if (!ReferenceEquals(updatedBuildings[i], sourceMap.Buildings[i]))
				{
					anyChanged = true;
					break;
				}
			}

			if (!anyChanged)
				return sourceMap;
		}

		return new OsmMap(
			sourceMap.Version,
			sourceMap.Bounds,
			sourceMap.BoundsDerivedFromNodes,
			nodes,
			updatedBuildings,
			sourceMap.Roads,
			sourceMap.Vegetation,
			sourceMap.Warnings,
			sourceMap.SkippedBuildings,
			sourceMap.SkippedRoads,
			sourceMap.SkippedVegetation,
			sourceMap.WaterBodies,
			sourceMap.LandusePolygons,
			sourceMap.Railways,
			sourceMap.Barriers,
			sourceMap.PointFeatures,
			sourceMap.PowerLines,
			sourceMap.Boundaries,
			sourceMap.Routes,
			sourceMap.Restrictions,
			sourceMap.IndoorPassages,
			sourceMap.IndoorAreas,
			sourceMap.RelationWarnings,
			sourceMap.Ways,
			sourceMap.Relations,
			sourceMap.Attributes);
	}

	private static IndexedRecord? FindBestMatch(
		IReadOnlyList<IndexedRecord> indexedRecords,
		Dictionary<(int X, int Y), List<IndexedRecord>> grid,
		double lat,
		double lon)
	{
		IndexedRecord? best = null;
		double bestDistSq = MatchToleranceDegrees * MatchToleranceDegrees;
		var seen = new HashSet<int>();

		foreach (IndexedRecord candidate in QueryGrid(grid, lat, lon))
		{
			if (!seen.Add(candidate.Index))
				continue;

			bool inside = PointInRing(lon, lat, candidate.Record.Coordinates!);
			double dLat = candidate.CentroidLat - lat;
			double dLon = candidate.CentroidLon - lon;
			double distSq = dLat * dLat + dLon * dLon;
			if (inside)
			{
				if (best is null || bestDistSq > 0)
				{
					best = candidate;
					bestDistSq = 0;
				}
			}
			else if (distSq < bestDistSq)
			{
				best = candidate;
				bestDistSq = distSq;
			}
		}

		return best;
	}

	private static OsmBuilding ApplyOvertureData(OsmBuilding building, OvertureBuildingRecord record)
	{
		string? resolvedKind = building.BuildingKind;
		if (string.IsNullOrWhiteSpace(resolvedKind) || string.Equals(resolvedKind, "yes", StringComparison.OrdinalIgnoreCase))
			resolvedKind = string.IsNullOrWhiteSpace(record.Subtype) ? resolvedKind : record.Subtype;
		double floorHeight = BuildingVerticalExtent.FloorHeightMeters(resolvedKind);

		bool useHeight = !building.HasExplicitHeight
			&& record.HeightMeters is double height && BuildingVerticalExtent.IsPlausibleHeight(height);
		bool useFloors = !building.HasExplicitLevels
			&& !useHeight
			&& record.NumFloors is double floors && BuildingVerticalExtent.IsPlausibleLevels(floors);

		double resolvedHeight = building.Height;
		double resolvedLevels = building.Levels;
		if (useHeight)
		{
			resolvedHeight = record.HeightMeters!.Value;
		}
		else if (useFloors)
		{
			resolvedLevels = record.NumFloors!.Value;
			if (!building.HasExplicitHeight)
				resolvedHeight = resolvedLevels * floorHeight;
		}

		double resolvedMinHeight = building.MinHeight;
		if (resolvedMinHeight <= 0 && record.MinHeightMeters is double minHeight && minHeight > 0 && minHeight < resolvedHeight)
			resolvedMinHeight = minHeight;
		else if (resolvedMinHeight <= 0 && record.MinFloor is double minFloor && minFloor > 0)
		{
			double derivedMin = minFloor * floorHeight;
			if (derivedMin > 0 && derivedMin < resolvedHeight)
				resolvedMinHeight = derivedMin;
		}

		bool changed = useHeight || useFloors || resolvedMinHeight != building.MinHeight;
		if (!changed)
			return building;

		return new OsmBuilding(building.Id, building.NodeIds, resolvedHeight, resolvedMinHeight, resolvedLevels, building.IsPart)
		{
			InnerNodeIds = building.InnerNodeIds,
			BuildingKind = resolvedKind,
			Name = building.Name,
			AddressStreet = building.AddressStreet,
			HouseNumber = building.HouseNumber,
			RoofShape = building.RoofShape,
			RoofHeight = building.RoofHeight,
			RoofAngleDegrees = building.RoofAngleDegrees,
			RoofDirectionDegrees = building.RoofDirectionDegrees,
			RoofOrientation = building.RoofOrientation,
			MinLevel = building.MinLevel,
			HasExplicitHeight = building.HasExplicitHeight,
			HasExplicitLevels = building.HasExplicitLevels,
			HeightSource = OvertureHeightSourceValue
		};
	}

	private static OsmBuilding? CreateBuildingFromOverture(
		OvertureBuildingRecord record,
		Dictionary<long, OsmNode> nodes,
		ref long nextNodeId,
		HashSet<long> usedBuildingIds,
		ref long nextBuildingId)
	{
		if (record.Coordinates is not { Count: >= 3 } outerRing)
			return null;

		string kind = string.IsNullOrWhiteSpace(record.Subtype) ? "yes" : record.Subtype.Trim().ToLowerInvariant();
		double floorHeight = BuildingVerticalExtent.FloorHeightMeters(kind);

		double height;
		double levels;
		if (record.HeightMeters is double explicitHeight && BuildingVerticalExtent.IsPlausibleHeight(explicitHeight))
		{
			height = explicitHeight;
			levels = record.NumFloors is double reportedFloors && BuildingVerticalExtent.IsPlausibleLevels(reportedFloors)
				? reportedFloors
				: Math.Max(1.0, Math.Round(height / floorHeight));
		}
		else if (record.NumFloors is double numFloors && BuildingVerticalExtent.IsPlausibleLevels(numFloors))
		{
			levels = numFloors;
			height = numFloors * floorHeight;
		}
		else
		{
			levels = 1;
			height = BuildingVerticalExtent.DefaultHeightMeters(kind);
		}

		double minHeight = 0;
		if (record.MinHeightMeters is double minMeters && minMeters > 0 && minMeters < height)
			minHeight = minMeters;
		else if (record.MinFloor is double minFloor && minFloor > 0)
		{
			double derived = minFloor * floorHeight;
			if (derived > 0 && derived < height)
				minHeight = derived;
		}

		long[] outerNodeIds = AllocateNodes(outerRing, nodes, ref nextNodeId);
		var innerRings = new List<long[]>();
		if (record.InnerRings is { Count: > 0 } sourceInners)
		{
			foreach (IReadOnlyList<(double Lon, double Lat)> inner in sourceInners)
			{
				if (inner.Count >= 3)
					innerRings.Add(AllocateNodes(inner, nodes, ref nextNodeId));
			}
		}

		while (usedBuildingIds.Contains(nextBuildingId))
			nextBuildingId--;
		long buildingId = nextBuildingId--;
		usedBuildingIds.Add(buildingId);

		return new OsmBuilding(buildingId, outerNodeIds, height, minHeight, levels, isPart: false)
		{
			InnerNodeIds = innerRings,
			BuildingKind = kind,
			HeightSource = OvertureHeightSourceValue
		};
	}

	private static long[] AllocateNodes(
		IReadOnlyList<(double Lon, double Lat)> ring,
		Dictionary<long, OsmNode> nodes,
		ref long nextNodeId)
	{
		var ids = new long[ring.Count];
		for (int i = 0; i < ring.Count; i++)
		{
			while (nodes.ContainsKey(nextNodeId))
				nextNodeId--;
			long id = nextNodeId--;
			nodes[id] = new OsmNode(id, ring[i].Lat, ring[i].Lon);
			ids[i] = id;
		}
		return ids;
	}

	private static bool TryBuildingCentroid(OsmMap map, OsmBuilding building, out double lat, out double lon)
	{
		lat = 0;
		lon = 0;
		int count = 0;
		foreach (long nodeId in building.NodeIds)
		{
			if (map.Nodes.TryGetValue(nodeId, out OsmNode? node))
			{
				lat += node.Lat;
				lon += node.Lon;
				count++;
			}
		}

		if (count == 0)
			return false;
		lat /= count;
		lon /= count;
		return true;
	}

	private static bool PointInRing(double lon, double lat, IReadOnlyList<(double Lon, double Lat)> ring)
	{
		bool inside = false;
		for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
		{
			double xi = ring[i].Lon, yi = ring[i].Lat;
			double xj = ring[j].Lon, yj = ring[j].Lat;
			bool intersect = ((yi > lat) != (yj > lat))
				&& (lon < (xj - xi) * (lat - yi) / (yj - yi) + xi);
			if (intersect)
				inside = !inside;
		}
		return inside;
	}

	private static (int X, int Y) Cell(double lat, double lon) =>
		((int)Math.Floor(lon / GridCellSizeDegrees), (int)Math.Floor(lat / GridCellSizeDegrees));

	private static void IndexBoundingBox(Dictionary<(int X, int Y), List<IndexedRecord>> grid, IndexedRecord indexed)
	{
		(int minX, int minY) = Cell(indexed.Bounds.MinLat, indexed.Bounds.MinLon);
		(int maxX, int maxY) = Cell(indexed.Bounds.MaxLat, indexed.Bounds.MaxLon);
		long cells = (long)(maxX - minX + 1) * (maxY - minY + 1);
		if (cells > MaxBoundingBoxCells)
		{
			AddToGrid(grid, indexed.CentroidLat, indexed.CentroidLon, indexed);
			return;
		}

		for (int x = minX; x <= maxX; x++)
		{
			for (int y = minY; y <= maxY; y++)
			{
				if (!grid.TryGetValue((x, y), out List<IndexedRecord>? list))
					grid[(x, y)] = list = new List<IndexedRecord>();
				list.Add(indexed);
			}
		}
	}

	private static void AddToGrid<T>(Dictionary<(int X, int Y), List<T>> grid, double lat, double lon, T value)
	{
		(int x, int y) = Cell(lat, lon);
		if (!grid.TryGetValue((x, y), out List<T>? list))
			grid[(x, y)] = list = new List<T>();
		list.Add(value);
	}

	private static IEnumerable<T> QueryGrid<T>(Dictionary<(int X, int Y), List<T>> grid, double lat, double lon)
	{
		(int cx, int cy) = Cell(lat, lon);
		for (int dx = -1; dx <= 1; dx++)
		{
			for (int dy = -1; dy <= 1; dy++)
			{
				if (grid.TryGetValue((cx + dx, cy + dy), out List<T>? list))
				{
					foreach (T item in list)
						yield return item;
				}
			}
		}
	}
}
