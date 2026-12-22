using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Osm2ValveMaps.Core;

/// <summary>Loads OpenStreetMap XML extracts into a projection-ready <see cref="OsmMap"/>.</summary>
public static class OsmReader
{
	private const double DefaultLevelHeight = 3.0;
	private const string DefaultHeightTag = "height";
	private const string DefaultMinHeightTag = "min_height";
	private const string DefaultLevelsTag = "building:levels";

	// Road/highway tags
	private const string HighwayTag = "highway";
	private const string NameTag = "name";
	private const string LayerTag = "layer";
	private const string BridgeTag = "bridge";
	private const string TunnelTag = "tunnel";
	private const string WidthTag = "width";
	private const string SurfaceTag = "surface";
	private const string OnewayTag = "oneway";
	private const string LanesTag = "lanes";

	// Vegetation tags
	private const string NaturalTag = "natural";
	private const string LanduseTag = "landuse";
	private const string SpeciesTag = "species";

	// Highway types we support
	private static readonly HashSet<string> SupportedHighwayTypes = new(StringComparer.OrdinalIgnoreCase)
	{
		"motorway", "trunk", "primary", "secondary", "tertiary",
		"motorway_link", "trunk_link", "primary_link", "secondary_link", "tertiary_link",
		"residential", "service", "unclassified", "road",
		"footway", "cycleway", "path", "pedestrian", "steps",
		"track", "bridleway"
	};

	// Vegetation types
	private static readonly HashSet<string> TreeNaturalTypes = new(StringComparer.OrdinalIgnoreCase) { "tree" };
	private static readonly HashSet<string> ForestNaturalTypes = new(StringComparer.OrdinalIgnoreCase) { "wood" };
	private static readonly HashSet<string> ForestLanduseTypes = new(StringComparer.OrdinalIgnoreCase) { "forest" };
	private static readonly HashSet<string> GrassLanduseTypes = new(StringComparer.OrdinalIgnoreCase) { "grass", "meadow" };
	private static readonly HashSet<string> ScrubNaturalTypes = new(StringComparer.OrdinalIgnoreCase) { "scrub", "heath" };

	private static XmlReaderSettings CreateSecureSettings()
	{
		return new XmlReaderSettings
		{
			// OSM extracts never need DTDs or external entities.
			DtdProcessing = DtdProcessing.Prohibit,
			XmlResolver = null,
			IgnoreComments = true,
			IgnoreProcessingInstructions = true,
			CloseInput = false
		};
	}

	public static OsmMap Load(string path)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		using FileStream stream = File.OpenRead(path);
		return Load(stream);
	}

	public static OsmMap Load(Stream stream)
	{
		ArgumentNullException.ThrowIfNull(stream);
		try
		{
			using XmlReader reader = XmlReader.Create(stream, CreateSecureSettings());
			XDocument document = XDocument.Load(reader, LoadOptions.None);
			return Parse(document);
		}
		catch (XmlException ex)
		{
			throw new OsmFormatException($"Invalid OSM XML: {ex.Message}", ex);
		}
	}

	public static OsmMap LoadXml(string xml)
	{
		if (string.IsNullOrWhiteSpace(xml))
			throw new OsmFormatException("The OSM XML is empty.");
		try
		{
			using var text = new StringReader(xml);
			using XmlReader reader = XmlReader.Create(text, CreateSecureSettings());
			XDocument document = XDocument.Load(reader, LoadOptions.None);
			return Parse(document);
		}
		catch (XmlException ex)
		{
			throw new OsmFormatException($"Invalid OSM XML: {ex.Message}", ex);
		}
	}

	private static OsmMap Parse(XDocument document)
	{
		XElement root = document.Root ?? throw new OsmFormatException("The XML document has no root element.");
		if (root.Name.LocalName != "osm")
			throw new OsmFormatException($"Expected an <osm> root element, found <{root.Name.LocalName}>.");

		string version = root.Attribute("version")?.Value ?? string.Empty;
		var warnings = new List<string>();
		var nodes = new Dictionary<long, OsmNode>();
		int invalidNodes = 0;

		foreach (XElement element in root.Elements())
		{
			if (element.Name.LocalName != "node")
				continue;

			if (!TryParseLong(element.Attribute("id")?.Value, out long id)
				|| !TryParseDouble(element.Attribute("lat")?.Value, out double lat)
				|| !TryParseDouble(element.Attribute("lon")?.Value, out double lon)
				|| !double.IsFinite(lat) || !double.IsFinite(lon) || lat < -90 || lat > 90 || lon < -180 || lon > 180)
			{
				invalidNodes++;
				continue;
			}

			nodes[id] = new OsmNode(id, lat, lon);
		}

		// Second pass: collect vegetation from nodes (natural=tree points)
		var nodeVegetation = new List<OsmVegetation>();
		foreach (XElement element in root.Elements())
		{
			if (element.Name.LocalName != "node")
				continue;

			if (!TryParseLong(element.Attribute("id")?.Value, out long id))
				continue;

			VegetationType? vegType = null;
			string? species = null;
			double? vegHeight = null;
			string? sourceTag = null;

			foreach (XElement child in element.Elements())
			{
				if (child.Name.LocalName != "tag")
					continue;

				string key = child.Attribute("k")?.Value ?? string.Empty;
				string value = child.Attribute("v")?.Value ?? string.Empty;

				if (key == NaturalTag)
				{
					vegType = ParseNaturalVegetation(value);
					if (vegType.HasValue)
						sourceTag = $"{NaturalTag}={value}";
				}
				else if (key == SpeciesTag)
				{
					if (!string.IsNullOrWhiteSpace(value))
						species = value;
				}
				else if (key == DefaultHeightTag)
				{
					double? parsedVegHeight = MeasurementParser.ParseLength(value);
					if (parsedVegHeight is > 0)
						vegHeight = parsedVegHeight;
				}
			}

			if (vegType.HasValue)
			{
				var veg = new OsmVegetation(id, [id], vegType.Value, species, vegHeight, sourceTag ?? string.Empty);
				nodeVegetation.Add(veg);
			}
		}

		if (invalidNodes > 0)
			warnings.Add($"Ignored {invalidNodes} malformed node(s).");

		bool boundsDerived = false;
		GeoBounds bounds;
		XElement? boundsElement = root.Elements().FirstOrDefault(e => e.Name.LocalName == "bounds");
		if (boundsElement is not null && TryParseBounds(boundsElement, out bounds))
		{
			boundsDerived = false;
		}
		else
		{
			if (nodes.Count == 0)
				throw new OsmFormatException("The OSM document has neither valid <bounds> nor any nodes.");

			double minLat = nodes.Values.Min(n => n.Lat);
			double maxLat = nodes.Values.Max(n => n.Lat);
			double minLon = nodes.Values.Min(n => n.Lon);
			double maxLon = nodes.Values.Max(n => n.Lon);
			bounds = new GeoBounds(minLat, maxLat, minLon, maxLon);
			boundsDerived = true;
			warnings.Add("The OSM document has no valid <bounds>; bounds were derived from nodes.");
		}

		if (nodes.Count == 0)
			throw new OsmFormatException("The OSM document contains no nodes.");

		var ways = new List<WayInfo>();
		var waysById = new Dictionary<long, WayInfo>();
		var buildingRelations = new List<BuildingRelation>();
		var roads = new List<OsmRoad>();
		var vegetation = new List<OsmVegetation>();

		foreach (XElement element in root.Elements())
		{
			switch (element.Name.LocalName)
			{
				case "way":
					ParseWay(element, ways, waysById, warnings, roads, vegetation, nodes);
					break;
				case "relation":
					BuildingRelation? relation = ParseBuildingRelation(element);
					if (relation is not null)
						buildingRelations.Add(relation);
					break;
			}
		}

		// Resolve building relations: when a building outline has at least one valid part,
		// the parts define the volumes and the outline itself must not be extruded.
		var relationPartIds = new HashSet<long>();
		var skippedOutlines = new HashSet<long>();
		foreach (BuildingRelation relation in buildingRelations)
		{
			var validPartIds = new List<long>();
			foreach (long partId in relation.PartIds)
			{
				if (waysById.TryGetValue(partId, out WayInfo? part) && !part.PartExplicitlyNo)
					validPartIds.Add(partId);
			}

			if (validPartIds.Count == 0)
				continue;

			foreach (long partId in validPartIds)
				relationPartIds.Add(partId);

			if (relation.OutlineId is long outlineId
				&& waysById.TryGetValue(outlineId, out WayInfo? outline)
				&& !outline.IsBuildingPart
				&& !outline.PartExplicitlyNo)
			{
				skippedOutlines.Add(outlineId);
			}
		}

		var buildings = new List<OsmBuilding>();
		int skippedBuildings = 0;
		foreach (WayInfo way in ways)
		{
			bool included = way.IsBuilding || way.IsBuildingPart || relationPartIds.Contains(way.Id);
			if (!included || skippedOutlines.Contains(way.Id))
				continue;

			OsmBuilding? building = TryBuildBuilding(way, nodes, warnings);
			if (building is null)
				skippedBuildings++;
			else
				buildings.Add(building);
		}

		// Add node-based vegetation (trees)
		vegetation.AddRange(nodeVegetation);

		// Count skipped roads and vegetation
		int skippedRoads = 0;
		int skippedVegetation = 0;

		return new OsmMap(
			version,
			bounds,
			boundsDerived,
			nodes,
			buildings,
			roads,
			vegetation,
			warnings,
			skippedBuildings,
			skippedRoads,
			skippedVegetation);
	}

	private static void ParseWay(XElement element, List<WayInfo> ways, Dictionary<long, WayInfo> waysById, List<string> warnings, List<OsmRoad> roads, List<OsmVegetation> vegetation, Dictionary<long, OsmNode> nodes)
	{
		if (!TryParseLong(element.Attribute("id")?.Value, out long id))
		{
			warnings.Add("Ignored a <way> without a numeric id.");
			return;
		}

		bool isBuilding = false;
		bool isBuildingPart = false;
		bool buildingExplicitlyNo = false;
		bool partExplicitlyNo = false;
		double? height = null;
		double? minHeight = null;
		double? levels = null;

		// Road fields
		string? highwayType = null;
		string? name = null;
		int? layer = null;
		bool isBridge = false;
		bool isTunnel = false;
		double? width = null;
		string? surface = null;
		bool oneway = false;
		int? lanes = null;

		// Vegetation fields
		VegetationType? vegType = null;
		string? species = null;
		double? vegHeight = null;
		string? sourceTag = null;

		var nodeIds = new List<long>();

		foreach (XElement child in element.Elements())
		{
			switch (child.Name.LocalName)
			{
				case "nd":
					if (TryParseLong(child.Attribute("ref")?.Value, out long refId))
						nodeIds.Add(refId);
					else
						nodeIds.Add(0); // forces the way to be rejected as incomplete
					break;
				case "tag":
					string key = child.Attribute("k")?.Value ?? string.Empty;
					string value = child.Attribute("v")?.Value ?? string.Empty;
					switch (key)
					{
						case "building":
							if (IsNo(value))
							{
								buildingExplicitlyNo = true;
							}
							else
							{
								isBuilding = true;
							}
							break;
						case "building:part":
							if (IsNo(value))
							{
								partExplicitlyNo = true;
							}
							else
							{
								isBuildingPart = true;
							}
							break;
						case DefaultHeightTag:
							double? parsedHeight = MeasurementParser.ParseLength(value);
							if (parsedHeight is > 0)
							{
								// If we're parsing a road/vegetation, this could be vegetation height
								// For buildings, it's building height
								if (highwayType is not null || vegType.HasValue)
									vegHeight = parsedHeight;
								else
									height = parsedHeight;
							}
							break;
						case DefaultMinHeightTag:
							double? parsedMinHeight = MeasurementParser.ParseLength(value);
							if (parsedMinHeight is not null)
								minHeight = parsedMinHeight;
							break;
						case DefaultLevelsTag:
							double? parsedLevels = MeasurementParser.ParseLevels(value);
							if (parsedLevels is not null)
								levels = parsedLevels;
							break;
						case HighwayTag:
							if (SupportedHighwayTypes.Contains(value))
								highwayType = value;
							break;
						case NameTag:
							if (!string.IsNullOrWhiteSpace(value))
								name = value;
							break;
						case LayerTag:
							if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedLayer))
								layer = parsedLayer;
							break;
						case BridgeTag:
							if (IsYes(value))
								isBridge = true;
							break;
						case TunnelTag:
							if (IsYes(value))
								isTunnel = true;
							break;
						case WidthTag:
							double? parsedWidth = MeasurementParser.ParseLength(value);
							if (parsedWidth is > 0)
								width = parsedWidth;
							break;
						case SurfaceTag:
							if (!string.IsNullOrWhiteSpace(value))
								surface = value;
							break;
						case OnewayTag:
							if (IsYes(value) || value == "-1")
								oneway = true;
							break;
						case LanesTag:
							if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedLanes))
								lanes = parsedLanes;
							break;
						case NaturalTag:
							vegType = ParseNaturalVegetation(value);
							if (vegType.HasValue)
								sourceTag = $"{NaturalTag}={value}";
							break;
						case LanduseTag:
							vegType = ParseLanduseVegetation(value);
							if (vegType.HasValue)
								sourceTag = $"{LanduseTag}={value}";
							break;
						case SpeciesTag:
							if (!string.IsNullOrWhiteSpace(value))
								species = value;
							break;
					}
					break;
			}
		}

		var way = new WayInfo(id, nodeIds.ToArray())
		{
			IsBuilding = isBuilding && !buildingExplicitlyNo,
			IsBuildingPart = isBuildingPart && !partExplicitlyNo,
			BuildingExplicitlyNo = buildingExplicitlyNo,
			PartExplicitlyNo = partExplicitlyNo,
			Height = height,
			MinHeight = minHeight,
			Levels = levels
		};
		ways.Add(way);
		waysById[id] = way;

		// Build road if highway tag present
		if (highwayType is not null && nodeIds.Count >= 2)
		{
			var road = new OsmRoad(id, nodeIds.ToArray(), highwayType, name, layer, isBridge, isTunnel, width, surface, oneway, lanes);
			roads.Add(road);
		}

		// Build vegetation if applicable
		if (vegType.HasValue && nodeIds.Count >= 1)
		{
			var veg = new OsmVegetation(id, nodeIds.ToArray(), vegType.Value, species, vegHeight, sourceTag ?? string.Empty);
			vegetation.Add(veg);
		}
	}

	private static VegetationType? ParseNaturalVegetation(string value)
	{
		if (TreeNaturalTypes.Contains(value))
			return VegetationType.Tree;
		if (ForestNaturalTypes.Contains(value))
			return VegetationType.Wood;
		if (ScrubNaturalTypes.Contains(value))
			return VegetationType.Scrub;
		return null;
	}

	private static VegetationType? ParseLanduseVegetation(string value)
	{
		if (ForestLanduseTypes.Contains(value))
			return VegetationType.Forest;
		if (GrassLanduseTypes.Contains(value))
			return value switch
			{
				"grass" => VegetationType.Grass,
				"meadow" => VegetationType.Meadow,
				_ => null
			};
		return null;
	}

	private static bool IsYes(string value) => string.Equals(value.Trim(), "yes", StringComparison.OrdinalIgnoreCase);

	private static BuildingRelation? ParseBuildingRelation(XElement element)
	{
		bool isBuildingRelation = false;
		long? outlineId = null;
		var partIds = new List<long>();

		foreach (XElement child in element.Elements())
		{
			switch (child.Name.LocalName)
			{
				case "tag":
					if (child.Attribute("k")?.Value == "type" && child.Attribute("v")?.Value == "building")
						isBuildingRelation = true;
					break;
				case "member":
					if (child.Attribute("type")?.Value != "way")
						break;
					string role = child.Attribute("role")?.Value ?? string.Empty;
					if (!TryParseLong(child.Attribute("ref")?.Value, out long refId))
						break;
					if (role == "outline")
						outlineId = refId;
					else if (role == "part")
						partIds.Add(refId);
					break;
			}
		}

		return isBuildingRelation ? new BuildingRelation(outlineId, partIds) : null;
	}

	private static OsmBuilding? TryBuildBuilding(WayInfo way, Dictionary<long, OsmNode> nodes, List<string> warnings)
	{
		if (way.NodeIds.Length < 3)
		{
			warnings.Add($"Skipped building way {way.Id}: fewer than three nodes.");
			return null;
		}

		var ring = new List<long>(way.NodeIds.Length);
		foreach (long nodeId in way.NodeIds)
		{
			if (ring.Count == 0 || ring[^1] != nodeId)
				ring.Add(nodeId);
		}

		if (ring.Count > 1 && ring[0] == ring[^1])
			ring.RemoveAt(ring.Count - 1);

		if (ring.Count < 3)
		{
			warnings.Add($"Skipped building way {way.Id}: fewer than three distinct nodes.");
			return null;
		}

		foreach (long nodeId in ring)
		{
			if (!nodes.ContainsKey(nodeId))
			{
				warnings.Add($"Skipped building way {way.Id}: referenced node {nodeId} is missing.");
				return null;
			}
		}

		if (way.NodeIds[0] != way.NodeIds[^1])
			warnings.Add($"Building way {way.Id} is not explicitly closed; treating its nodes as a closed ring.");

		double levels = way.Levels ?? 0;
		if (levels <= 0)
			levels = 1;
		double height = way.Height ?? levels * DefaultLevelHeight;
		if (height <= 0 || !double.IsFinite(height))
			height = DefaultLevelHeight;

		double minHeight = way.MinHeight ?? 0;
		if (!double.IsFinite(minHeight) || minHeight < 0)
			minHeight = 0;
		if (minHeight >= height)
		{
			warnings.Add($"Building way {way.Id} has min_height >= height; using min_height 0.");
			minHeight = 0;
		}

		return new OsmBuilding(way.Id, ring.ToArray(), height, minHeight, levels, way.IsBuildingPart);
	}

	private static bool TryParseBounds(XElement bounds, out GeoBounds result)
	{
		result = default;
		if (!TryParseDouble(bounds.Attribute("minlat")?.Value, out double minLat)
			|| !TryParseDouble(bounds.Attribute("maxlat")?.Value, out double maxLat)
			|| !TryParseDouble(bounds.Attribute("minlon")?.Value, out double minLon)
			|| !TryParseDouble(bounds.Attribute("maxlon")?.Value, out double maxLon))
			return false;

		if (!double.IsFinite(minLat) || !double.IsFinite(maxLat) || !double.IsFinite(minLon) || !double.IsFinite(maxLon)
			|| minLat < -90 || maxLat > 90 || minLon < -180 || maxLon > 180
			|| minLat > maxLat || minLon > maxLon)
			return false;

		result = new GeoBounds(minLat, maxLat, minLon, maxLon);
		return true;
	}

	private static bool TryParseLong(string? text, out long value)
	{
		return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
	}

	private static bool TryParseDouble(string? text, out double value)
	{
		return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
	}

	private static bool IsNo(string value) => string.Equals(value.Trim(), "no", StringComparison.OrdinalIgnoreCase);

	private sealed class WayInfo
	{
		public WayInfo(long id, long[] nodeIds)
		{
			Id = id;
			NodeIds = nodeIds;
		}

		public long Id { get; }
		public long[] NodeIds { get; }
		public bool IsBuilding { get; init; }
		public bool IsBuildingPart { get; init; }
		public bool BuildingExplicitlyNo { get; init; }
		public bool PartExplicitlyNo { get; init; }
		public double? Height { get; init; }
		public double? MinHeight { get; init; }
		public double? Levels { get; init; }
	}

	private sealed record BuildingRelation(long? OutlineId, List<long> PartIds);
}
