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
	private const string SidewalkTag = "sidewalk";
	private const string SidewalkLeftTag = "sidewalk:left";
	private const string SidewalkRightTag = "sidewalk:right";

	// Vegetation tags
	private const string NaturalTag = "natural";
	private const string LanduseTag = "landuse";
	private const string SpeciesTag = "species";

	// Layer tags (water, landuse, railways, barriers, power, indoor, boundaries, addresses)
	private const string WaterTag = "water";
	private const string WaterwayTag = "waterway";
	private const string RailwayTag = "railway";
	private const string GaugeTag = "gauge";
	private const string ElectrifiedTag = "electrified";
	private const string TrolleyWireTag = "trolley_wire";
	private const string BarrierTag = "barrier";
	private const string BoundaryTag = "boundary";
	private const string AdminLevelTag = "admin_level";
	private const string IndoorTag = "indoor";
	private const string LevelTag = "level";
	private const string PowerTag = "power";
	private const string VoltageTag = "voltage";
	private const string LeisureTag = "leisure";
	private const string AddrStreetTag = "addr:street";
	private const string AddrHouseNumberTag = "addr:housenumber";
	private const string DirectionTag = "direction";
	private const string TrafficSignalsDirectionTag = "traffic_signals:direction";
	private const string BuildingPassageValue = "building_passage";

	/// <summary>Linear railway values rendered as tracks; stations/platforms/areas are excluded.</summary>
	private static readonly HashSet<string> TrackRailwayTypes = new(StringComparer.OrdinalIgnoreCase)
	{
		"rail", "tram", "subway", "light_rail", "narrow_gauge", "monorail", "funicular"
	};

	/// <summary>Linear waterway values rendered as ribbons.</summary>
	private static readonly HashSet<string> LinearWaterwayTypes = new(StringComparer.OrdinalIgnoreCase)
	{
		"river", "stream", "canal", "ditch", "drain"
	};

	/// <summary>Linear barrier values rendered as low walls.</summary>
	private static readonly HashSet<string> LinearBarrierTypes = new(StringComparer.OrdinalIgnoreCase)
	{
		"wall", "fence", "hedge", "retaining_wall", "city_wall", "guard_rail"
	};

	/// <summary>Landuse values rendered as ground patches (forest/grass/meadow go to vegetation instead).</summary>
	private static readonly HashSet<string> LandusePolygonTypes = new(StringComparer.OrdinalIgnoreCase)
	{
		"residential", "commercial", "industrial", "retail", "construction",
		"cemetery", "garages", "quarry", "landfill", "brownfield"
	};

	/// <summary>Leisure values rendered as landuse ground patches (park/pitch/parking-like areas).</summary>
	private static readonly HashSet<string> LeisurePolygonTypes = new(StringComparer.OrdinalIgnoreCase)
	{
		"park", "garden", "pitch", "playground", "sports_centre", "stadium", "nature_reserve", "recreation_ground"
	};

	/// <summary>Amenity values that are areas rendered as landuse ground patches.</summary>
	private static readonly HashSet<string> AreaAmenityTypes = new(StringComparer.OrdinalIgnoreCase)
	{
		"parking", "school", "university", "college", "marketplace"
	};

	/// <summary>Power values rendered as overhead lines.</summary>
	private static readonly HashSet<string> OverheadPowerTypes = new(StringComparer.OrdinalIgnoreCase)
	{
		"line", "minor_line"
	};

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
		if (path.EndsWith(".pbf", StringComparison.OrdinalIgnoreCase) || LooksLikePbf(stream))
			return OsmPbfDecoder.Load(stream);
		return LoadXmlStream(stream);
	}

	/// <summary>
	/// Detects a PBF stream from the 4-byte big-endian block-header length and the OSMHeader block
	/// type that follows. Streams that cannot seek are treated as XML.
	/// </summary>
	private static bool LooksLikePbf(Stream stream)
	{
		if (!stream.CanSeek || stream.Length - stream.Position < 4)
			return false;

		long origin = stream.Position;
		try
		{
			Span<byte> prefix = stackalloc byte[4];
			stream.ReadExactly(prefix);
			int headerSize = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(prefix);
			if (headerSize <= 0 || headerSize > PbfBlockReader.MaxHeaderSize || stream.Length - origin < 4 + headerSize)
				return false;

			stream.Position = origin + 4;
			byte[] header = new byte[headerSize];
			stream.ReadExactly(header);
			return header.AsSpan().IndexOf("OSMHeader"u8) >= 0;
		}
		finally
		{
			stream.Position = origin;
		}
	}

	public static OsmMap Load(Stream stream)
	{
		ArgumentNullException.ThrowIfNull(stream);
		if (LooksLikePbf(stream))
			return OsmPbfDecoder.Load(stream);
		return LoadXmlStream(stream);
	}

	private static OsmMap LoadXmlStream(Stream stream)
	{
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

	private sealed record RawPrimitive(XElement Element, string? Action);

	private static OsmMap Parse(XDocument document)
	{
		XElement root = document.Root ?? throw new OsmFormatException("The XML document has no root element.");
		if (root.Name.LocalName is not ("osm" or "osmChange"))
			throw new OsmFormatException($"Expected an <osm> root element, found <{root.Name.LocalName}>.");

		bool isOsmChange = root.Name.LocalName == "osmChange";
		string version = root.Attribute("version")?.Value ?? string.Empty;
		var warnings = new List<string>();
		var rootAttributes = ReadXmlAttributes(root);

		var rawNodes = new List<RawPrimitive>();
		var rawWays = new List<RawPrimitive>();
		var rawRelations = new List<RawPrimitive>();
		CollectPrimitives(root, isOsmChange, rawNodes, rawWays, rawRelations);

		// History dumps repeat IDs with increasing versions; keep the latest state of each primitive.
		var selectedNodes = SelectCurrentVersions(rawNodes, "node", warnings);
		var selectedWays = SelectCurrentVersions(rawWays, "way", warnings);
		var selectedRelations = SelectCurrentVersions(rawRelations, "relation", warnings);

		var nodes = new Dictionary<long, OsmNode>();
		var nodeVegetation = new List<OsmVegetation>();
		var pointFeatures = new List<OsmPointFeature>();
		int invalidNodes = 0;

		foreach (RawPrimitive raw in selectedNodes)
		{
			XElement element = raw.Element;
			if (!TryParseLong(element.Attribute("id")?.Value, out long id))
				continue;

			var tags = ReadXmlTags(element);
			if (!TryParseDouble(element.Attribute("lat")?.Value, out double lat)
				|| !TryParseDouble(element.Attribute("lon")?.Value, out double lon)
				|| !double.IsFinite(lat) || !double.IsFinite(lon) || lat < -90 || lat > 90 || lon < -180 || lon > 180)
			{
				invalidNodes++;
				continue;
			}

			double? elevation = AddNodeTags(id, tags, true, nodeVegetation, pointFeatures);
			nodes[id] = new OsmNode(id, lat, lon)
			{
				ElevationMeters = elevation,
				Tags = ToTagDictionary(tags),
				Metadata = ReadXmlMetadata(element),
				Attributes = ReadXmlAttributes(element)
			};
		}

		if (invalidNodes > 0)
			warnings.Add($"Ignored {invalidNodes} malformed node(s).");

		var parsed = new ParsedOsm
		{
			Version = version,
			ExplicitBounds = TryReadXmlBounds(root),
			Nodes = nodes,
			InvalidNodes = invalidNodes,
			NodeVegetation = nodeVegetation,
			PointFeatures = pointFeatures,
			Warnings = warnings,
			RootAttributes = rootAttributes
		};

		foreach (RawPrimitive raw in selectedWays)
			ParseWay(raw.Element, parsed);

		foreach (RawPrimitive raw in selectedRelations)
			ParseRelation(raw.Element, parsed);

		return Resolve(parsed);
	}

	/// <summary>
	/// Collects top-level primitives and, for osmChange documents, the primitives wrapped in
	/// &lt;create&gt;/&lt;modify&gt;/&lt;delete&gt; blocks. Other top-level elements (bounds, note,
	/// meta, remark, changeset) are ignored here.
	/// </summary>
	private static void CollectPrimitives(
		XElement root,
		bool isOsmChange,
		List<RawPrimitive> nodes,
		List<RawPrimitive> ways,
		List<RawPrimitive> relations)
	{
		foreach (XElement element in root.Elements())
		{
			switch (element.Name.LocalName)
			{
				case "node":
					nodes.Add(new RawPrimitive(element, null));
					break;
				case "way":
					ways.Add(new RawPrimitive(element, null));
					break;
				case "relation":
					relations.Add(new RawPrimitive(element, null));
					break;
				case "create":
				case "modify":
				case "delete":
					if (!isOsmChange)
						break;
					CollectChangeBlock(element, element.Name.LocalName, nodes, ways, relations);
					break;
			}
		}
	}

	private static void CollectChangeBlock(
		XElement block,
		string action,
		List<RawPrimitive> nodes,
		List<RawPrimitive> ways,
		List<RawPrimitive> relations)
	{
		foreach (XElement child in block.Elements())
		{
			switch (child.Name.LocalName)
			{
				case "node":
					nodes.Add(new RawPrimitive(child, action));
					break;
				case "way":
					ways.Add(new RawPrimitive(child, action));
					break;
				case "relation":
					relations.Add(new RawPrimitive(child, action));
					break;
			}
		}
	}

	/// <summary>
	/// Collapses repeated IDs to one primitive: the highest version wins (later document order on
	/// ties), and invisible/deleted versions are dropped. Reports what was collapsed in warnings.
	/// </summary>
	private static List<RawPrimitive> SelectCurrentVersions(List<RawPrimitive> raw, string kind, List<string> warnings)
	{
		var byId = new Dictionary<long, (RawPrimitive Raw, int Version, bool Visible, int Order)>();
		int order = 0;
		int malformed = 0;
		int duplicateSameVersion = 0;
		int historyVersioned = 0;
		int deleted = 0;

		foreach (RawPrimitive rawPrimitive in raw)
		{
			order++;
			XElement element = rawPrimitive.Element;
			if (!TryParseLong(element.Attribute("id")?.Value, out long id))
			{
				malformed++;
				continue;
			}

			bool deleteAction = string.Equals(rawPrimitive.Action, "delete", StringComparison.OrdinalIgnoreCase)
				|| string.Equals(element.Attribute("action")?.Value, "delete", StringComparison.OrdinalIgnoreCase);
			bool visible = !deleteAction
				&& !string.Equals(element.Attribute("visible")?.Value?.Trim(), "false", StringComparison.OrdinalIgnoreCase);
			int version = int.TryParse(element.Attribute("version")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedVersion)
				? parsedVersion
				: 0;

			if (!byId.TryGetValue(id, out var current))
			{
				byId[id] = (rawPrimitive, version, visible, order);
				continue;
			}

			bool replace = version > current.Version || (version == current.Version && order > current.Order);
			if (replace)
			{
				if (current.Version > 0 && version > 0 && current.Version != version)
					historyVersioned++;
				else
					duplicateSameVersion++;
				byId[id] = (rawPrimitive, version, visible, order);
			}
			else if (version > 0 && current.Version > 0 && version != current.Version)
			{
				historyVersioned++;
			}
			else
			{
				duplicateSameVersion++;
			}
		}

		var alive = new List<(int Order, RawPrimitive Raw)>();
		foreach (var entry in byId.Values)
		{
			if (entry.Visible)
				alive.Add((entry.Order, entry.Raw));
			else
				deleted++;
		}
		alive.Sort((a, b) => a.Order.CompareTo(b.Order));

		if (malformed > 0)
			warnings.Add($"Ignored {malformed} <{kind}> element(s) without a numeric id.");
		if (duplicateSameVersion > 0)
			warnings.Add($"Ignored {duplicateSameVersion} duplicate <{kind}> element(s) with the same id.");
		if (historyVersioned > 0)
			warnings.Add($"Selected the latest version of {historyVersioned} history-style <{kind}> element(s).");
		if (deleted > 0)
			warnings.Add($"Skipped {deleted} deleted <{kind}> element(s).");

		return alive.Select(a => a.Raw).ToList();
	}

	private static IReadOnlyDictionary<string, string> ReadXmlAttributes(XElement element)
	{
		if (!element.HasAttributes)
			return OsmElementEmpty.Attributes;
		var attributes = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (XAttribute attribute in element.Attributes())
			attributes[attribute.Name.LocalName] = attribute.Value;
		return attributes;
	}

	private static List<(string Key, string Value)> ReadXmlTags(XElement element)
	{
		var tags = new List<(string Key, string Value)>();
		foreach (XElement child in element.Elements())
		{
			if (child.Name.LocalName != "tag")
				continue;
			string key = child.Attribute("k")?.Value ?? string.Empty;
			string value = child.Attribute("v")?.Value ?? string.Empty;
			if (key.Length > 0)
				tags.Add((key, value));
		}
		return tags;
	}

	internal static IReadOnlyDictionary<string, string> ToTagDictionary(IEnumerable<(string Key, string Value)> tags)
	{
		var map = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach ((string key, string value) in tags)
		{
			if (key.Length > 0)
				map[key] = value;
		}
		return map.Count == 0 ? OsmElementEmpty.Tags : map;
	}

	private static OsmElementMetadata ReadXmlMetadata(XElement element)
	{
		int? version = int.TryParse(element.Attribute("version")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedVersion)
			? parsedVersion
			: null;
		DateTimeOffset? timestamp = DateTimeOffset.TryParse(
			element.Attribute("timestamp")?.Value,
			CultureInfo.InvariantCulture,
			DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
			out DateTimeOffset parsedTimestamp)
			? parsedTimestamp
			: null;
		long? changeset = TryParseLong(element.Attribute("changeset")?.Value, out long parsedChangeset) ? parsedChangeset : null;
		long? uid = TryParseLong(element.Attribute("uid")?.Value, out long parsedUid) ? parsedUid : null;
		string? user = element.Attribute("user")?.Value;
		bool? visible = element.Attribute("visible")?.Value?.Trim().ToLowerInvariant() switch
		{
			"true" => true,
			"false" => false,
			_ => null
		};
		bool isDeleted = string.Equals(element.Attribute("action")?.Value, "delete", StringComparison.OrdinalIgnoreCase);

		if (version is null && timestamp is null && changeset is null && uid is null && user is null && visible is null && !isDeleted)
			return OsmElementMetadata.Empty;

		return new OsmElementMetadata
		{
			Version = version,
			Timestamp = timestamp,
			Changeset = changeset,
			User = user,
			Uid = uid,
			Visible = visible,
			IsDeleted = isDeleted
		};
	}

	private static void ParseRelation(XElement element, ParsedOsm parsed)
	{
		if (!TryParseLong(element.Attribute("id")?.Value, out long id))
			return;

		var tags = ReadXmlTags(element);
		var members = new List<OsmRelationMember>();
		foreach (XElement child in element.Elements())
		{
			if (child.Name.LocalName != "member")
				continue;
			string memberType = child.Attribute("type")?.Value ?? string.Empty;
			string role = child.Attribute("role")?.Value ?? string.Empty;
			if (!TryParseLong(child.Attribute("ref")?.Value, out long refId))
				continue;
			OsmElementType? type = memberType switch
			{
				"node" => OsmElementType.Node,
				"way" => OsmElementType.Way,
				"relation" => OsmElementType.Relation,
				_ => null
			};
			if (type is null)
			{
				parsed.Warnings.Add($"Ignored relation member {refId} with unknown type '{memberType}' on relation {id}.");
				continue;
			}
			members.Add(new OsmRelationMember(type.Value, refId, role));
		}

		AddRelation(new OsmRelation(id, ToTagDictionary(tags), members)
		{
			Metadata = ReadXmlMetadata(element),
			Attributes = ReadXmlAttributes(element)
		}, parsed);
	}

	/// <summary>
	/// Stores a parsed relation verbatim. Relation semantics are interpreted during
	/// <see cref="Resolve"/> once every way and relation is known, so members may be nested,
	/// forward-referenced or out of order.
	/// </summary>
	internal static void AddRelation(OsmRelation relation, ParsedOsm parsed)
	{
		parsed.Relations.Add(relation);
	}

	private static GeoBounds? TryReadXmlBounds(XElement root)
	{
		XElement? boundsElement = root.Elements().FirstOrDefault(e => e.Name.LocalName == "bounds");
		if (boundsElement is not null && TryParseBounds(boundsElement, out GeoBounds bounds))
			return bounds;
		return null;
	}

	/// <summary>
	/// Interprets the tags of a single node (tree, point feature). Both format readers call this,
	/// so point classification is defined once.
	/// </summary>
	internal static double? AddNodeTags(
		long id,
		IReadOnlyList<(string Key, string Value)> nodeTags,
		bool nodeIsValid,
		List<OsmVegetation> nodeVegetation,
		List<OsmPointFeature> pointFeatures)
	{
		VegetationType? vegType = null;
		string? species = null;
		double? vegHeight = null;
		double? elevationMeters = null;
		string? sourceTag = null;
		var tags = new Dictionary<string, string>(StringComparer.Ordinal);

		foreach ((string key, string value) in nodeTags)
		{
			if (key.Length > 0)
				tags[key] = value;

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
			else if (key == "ele")
			{
				elevationMeters = ParseElevation(value);
			}
		}

		if (vegType.HasValue)
		{
			var veg = new OsmVegetation(id, [id], vegType.Value, species, vegHeight, sourceTag ?? string.Empty);
			nodeVegetation.Add(veg);
		}

		if (nodeIsValid && ClassifyPoint(tags, out OsmPointKind kind, out OsmLayer layer))
		{
			pointFeatures.Add(new OsmPointFeature(
				id,
				id,
				kind,
				layer,
				tags.TryGetValue(NameTag, out string? pointName) ? pointName : null,
				tags.TryGetValue(TrafficSignalsDirectionTag, out string? dir1) ? dir1
					: tags.TryGetValue(DirectionTag, out string? dir2) ? dir2 : null)
			{
				Kerb = tags.TryGetValue("kerb", out string? kerb) ? kerb : null,
				CrossingMarkings = tags.TryGetValue("crossing:markings", out string? markings) ? markings : null,
				CrossingIsland = tags.TryGetValue("crossing:island", out string? island) && IsYes(island),
			});
		}

		return elevationMeters;
	}

	internal sealed class ParsedOsm
	{
		public string Version { get; set; } = string.Empty;
		public GeoBounds? ExplicitBounds { get; set; }
		public Dictionary<long, OsmNode> Nodes { get; init; } = new();
		public int InvalidNodes { get; set; }
		public List<OsmVegetation> NodeVegetation { get; init; } = new();
		public List<OsmPointFeature> PointFeatures { get; init; } = new();
		public List<WayInfo> Ways { get; init; } = new();
		public Dictionary<long, WayInfo> WaysById { get; init; } = new();
		public List<BuildingRelation> BuildingRelations { get; init; } = new();
		public List<MultipolygonBuilding> MultipolygonBuildings { get; init; } = new();
		public List<MultipolygonWater> MultipolygonWaters { get; init; } = new();
		public LayerCollections Layers { get; init; } = new();
		public List<OsmRoad> Roads { get; init; } = new();
		public List<OsmVegetation> WayVegetation { get; init; } = new();
		public List<string> Warnings { get; init; } = new();
		/// <summary>Current PBF block string table; XML readers leave it empty.</summary>
		public List<string> StringTable { get; init; } = new();
		public List<OsmRelation> Relations { get; init; } = new();
		public IReadOnlyDictionary<string, string> RootAttributes { get; init; } = OsmElementEmpty.Attributes;
	}

	internal static OsmMap Finish(ParsedOsm parsed) => Resolve(parsed);

	private static OsmMap Resolve(ParsedOsm parsed)
	{
		string version = parsed.Version;
		List<string> warnings = parsed.Warnings;
		Dictionary<long, OsmNode> nodes = parsed.Nodes;
		int invalidNodes = parsed.InvalidNodes;
		ProcessRelations(parsed);

		bool boundsDerived = false;
		GeoBounds bounds;
		if (parsed.ExplicitBounds is GeoBounds explicitBounds)
		{
			bounds = explicitBounds;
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
			warnings.Add("The OSM document has no valid bounds; bounds were derived from nodes.");
		}

		if (nodes.Count == 0)
			throw new OsmFormatException("The OSM document contains no nodes.");

		List<WayInfo> ways = parsed.Ways;
		Dictionary<long, WayInfo> waysById = parsed.WaysById;
		List<BuildingRelation> buildingRelations = parsed.BuildingRelations;
		List<MultipolygonBuilding> multipolygonBuildings = parsed.MultipolygonBuildings;
		LayerCollections layers = parsed.Layers;
		List<OsmRoad> roads = parsed.Roads;
		List<OsmVegetation> vegetation = parsed.WayVegetation;
		List<OsmVegetation> nodeVegetation = parsed.NodeVegetation;
		List<OsmPointFeature> pointFeatures = parsed.PointFeatures;
		_ = invalidNodes;

		int waysWithMissingNodes = 0;
		foreach (WayInfo way in ways)
		{
			if (way.NodeIds.Any(nodeId => !nodes.ContainsKey(nodeId)))
				waysWithMissingNodes++;
		}
		if (waysWithMissingNodes > 0)
			warnings.Add($"{waysWithMissingNodes} way(s) reference nodes that are missing from the document.");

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

		// Multipolygon buildings: outer ways inherit the relation's building tags.
		var multipolygonInnerIds = new HashSet<long>();
		var innerRingsByOuter = new Dictionary<long, List<long[]>>();
		foreach (MultipolygonBuilding multipolygon in multipolygonBuildings)
		{
			var innerRings = new List<long[]>();
			foreach (long[] inner in JoinWayRings(multipolygon.InnerWayIds, waysById))
			{
				long[] opened = OpenRing(inner);
				if (opened.Length >= 3 && opened.All(nodes.ContainsKey))
					innerRings.Add(opened);
			}

			var outerWays = new List<(long Id, WayInfo Way)>();
			foreach (long outerId in multipolygon.OuterWayIds)
			{
				if (!waysById.TryGetValue(outerId, out WayInfo? outer))
					continue;
				outerWays.Add((outerId, outer));
			}

			// Only assign an inner ring to the outer ring that actually contains it.
			var unassignedInner = new List<long[]>(innerRings);
			foreach ((long outerId, WayInfo outer) in outerWays)
			{
				outer.IsBuilding = true;
				outer.Height ??= multipolygon.Height;
				outer.MinHeight ??= multipolygon.MinHeight;
				outer.Levels ??= multipolygon.Levels;
				outer.BuildingKind ??= multipolygon.BuildingKind;
				outer.Name ??= multipolygon.Name;
				outer.RoofShape ??= multipolygon.RoofShape;
				outer.RoofHeight ??= multipolygon.RoofHeight;
				outer.RoofAngleDegrees ??= multipolygon.RoofAngleDegrees;
				outer.RoofDirectionDegrees ??= multipolygon.RoofDirectionDegrees;
				outer.RoofOrientation ??= multipolygon.RoofOrientation;
				outer.MinLevel ??= multipolygon.MinLevel;
				if (outer.RoofHeight is null && multipolygon.RoofLevels is double roofLevels && outer.Levels is double buildingLevels)
					outer.RoofHeight = roofLevels * (buildingLevels > roofLevels ? 0 : 1);
				relationPartIds.Add(outerId);

				var assigned = new List<long[]>();
				foreach (long[] innerRing in unassignedInner)
				{
					if (RingContainsRing(outer.NodeIds, innerRing, nodes))
						assigned.Add(innerRing);
				}
				if (assigned.Count > 0)
				{
					if (!innerRingsByOuter.TryGetValue(outerId, out List<long[]>? list))
						innerRingsByOuter[outerId] = list = new List<long[]>();
					list.AddRange(assigned);
					unassignedInner.RemoveAll(assigned.Contains);
				}
			}
			foreach (long innerId in multipolygon.InnerWayIds)
				multipolygonInnerIds.Add(innerId);
			if (unassignedInner.Count > 0)
				layers.RelationWarnings.Add($"Multipolygon building relation has {unassignedInner.Count} inner ring(s) not contained by any outer way; skipped.");
		}
		if (multipolygonInnerIds.Count > 0)
			layers.RelationWarnings.Add($"Cut {multipolygonInnerIds.Count} multipolygon inner ring(s) out of their buildings as courtyards.");

		var buildings = new List<OsmBuilding>();
		int skippedBuildings = 0;
		foreach (WayInfo way in ways)
		{
			if (multipolygonInnerIds.Contains(way.Id) && !way.IsBuildingPart)
				continue;
			bool included = way.IsBuilding || way.IsBuildingPart || relationPartIds.Contains(way.Id);
			if (!included || skippedOutlines.Contains(way.Id))
				continue;

			OsmBuilding? building = TryBuildBuilding(
				way,
				nodes,
				warnings,
				innerRingsByOuter.TryGetValue(way.Id, out List<long[]>? innerRings) ? innerRings : null);
			if (building is null)
				skippedBuildings++;
			else
				buildings.Add(building);
		}

		// A way turned into a building by a multipolygon relation (for example a park outline
		// reused as the building shape) must not also stay in the landuse layer.
		var buildingWayIds = new HashSet<long>(buildings.Select(building => building.Id));
		layers.LandusePolygons.RemoveAll(polygon => buildingWayIds.Contains(polygon.Id));

		var buildsWater = parsed.MultipolygonWaters;
		int waterInnerCount = 0;
		foreach (MultipolygonWater relation in buildsWater)
		{
			List<long[]> outerRings = JoinWayRings(relation.OuterWayIds, waysById);
			var innerRings = new List<long[]>();
			foreach (long[] inner in JoinWayRings(relation.InnerWayIds, waysById))
			{
				long[] opened = OpenRing(inner);
				if (opened.Length >= 3 && opened.All(nodes.ContainsKey))
					innerRings.Add(opened);
			}
			foreach (long[] outer in outerRings)
			{
				long[] opened = OpenRing(outer);
				if (opened.Length < 3 || !opened.All(nodes.ContainsKey))
					continue;
				layers.WaterBodies.Add(new OsmWaterBody(relation.Id, opened, relation.WaterType, relation.Name, false, 0)
				{
					InnerNodeIds = innerRings
				});
				waterInnerCount += innerRings.Count;
			}
		}
		if (waterInnerCount > 0)
			layers.RelationWarnings.Add($"Cut {waterInnerCount} multipolygon inner ring(s) out of water bodies as islands.");

		// Expand boundary relations into full boundary ways (deduplicated against tagged ways).
		var directBoundaryWayIds = new HashSet<long>(layers.Boundaries.Select(b => b.Id));
		foreach ((long relationId, long[] wayIds, string boundaryType, string? boundaryName, int? adminLevel) in layers.PendingBoundaryRelations)
		{
			int index = 0;
			foreach (long wayId in wayIds)
			{
				if (directBoundaryWayIds.Contains(wayId) || !waysById.TryGetValue(wayId, out WayInfo? member))
					continue;
				layers.Boundaries.Add(new OsmBoundary(
					unchecked(relationId * 100000L + index++),
					member.NodeIds.ToArray(),
					boundaryType,
					boundaryName,
					adminLevel));
			}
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
			skippedVegetation,
			layers.WaterBodies,
			layers.LandusePolygons,
			layers.Railways,
			layers.Barriers,
			pointFeatures,
			layers.PowerLines,
			layers.Boundaries,
			layers.Routes,
			layers.Restrictions,
			layers.IndoorPassages,
			layers.IndoorAreas,
			layers.RelationWarnings,
			ways.Select(ToOsmWay).ToList(),
			parsed.Relations,
			parsed.RootAttributes);
	}

	private static OsmWay ToOsmWay(WayInfo way)
	{
		return new OsmWay(way.Id, way.NodeIds, way.Tags)
		{
			Metadata = way.Metadata,
			Attributes = way.Attributes
		};
	}

	private static void ParseWay(XElement element, ParsedOsm parsed)
	{
		if (!TryParseLong(element.Attribute("id")?.Value, out long id))
			return;

		var nodeIds = new List<long>();
		int malformedRefs = 0;
		foreach (XElement child in element.Elements())
		{
			if (child.Name.LocalName != "nd")
				continue;
			if (TryParseLong(child.Attribute("ref")?.Value, out long refId))
				nodeIds.Add(refId);
			else
				malformedRefs++;
		}
		if (malformedRefs > 0)
			parsed.Warnings.Add($"Way {id} has {malformedRefs} malformed node reference(s).");

		List<(string Key, string Value)> tags = ReadXmlTags(element);
		AddWay(
			id,
			tags,
			nodeIds.ToArray(),
			parsed.Ways,
			parsed.WaysById,
			parsed.Warnings,
			parsed.Roads,
			parsed.WayVegetation,
			parsed.Layers,
			ReadXmlMetadata(element),
			ReadXmlAttributes(element));
	}

	/// <summary>
	/// Interprets a way's tags into a <see cref="WayInfo"/> and the layer features it produces.
	/// Both format readers call this, so tag handling is defined once.
	/// </summary>
	internal static void AddWay(
		long id,
		IReadOnlyList<(string Key, string Value)> tags,
		long[] nodeIds,
		List<WayInfo> ways,
		Dictionary<long, WayInfo> waysById,
		List<string> warnings,
		List<OsmRoad> roads,
		List<OsmVegetation> vegetation,
		LayerCollections layers,
		OsmElementMetadata? metadata = null,
		IReadOnlyDictionary<string, string>? attributes = null)
	{
		_ = warnings;
		bool isBuilding = false;
		bool isBuildingPart = false;
		bool buildingExplicitlyNo = false;
		bool partExplicitlyNo = false;
		double? height = null;
		double? minHeight = null;
		double? levels = null;
		string? roofShape = null;
		double? roofHeight = null;
		double? roofAngle = null;
		double? roofDirectionDegrees = null;
		string? roofOrientation = null;
		double? buildingMinLevel = null;
		bool? isEmbankment = null;
		double? featureHeight = null;
		double? elevationMeters = null;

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

		// Layer fields
		string? buildingKind = null;
		string? addressStreet = null;
		string? houseNumber = null;
		string? tunnelValue = null;
		string? naturalValue = null;
		string? waterValue = null;
		string? waterwayValue = null;
		string? landuseValue = null;
		string? leisureValue = null;
		string? amenityValue = null;
		string? railwayValue = null;
		string? barrierValue = null;
		string? boundaryValue = null;
		int? adminLevel = null;
		string? indoorValue = null;
		double? levelValue = null;
		string? powerValue = null;
		double? voltage = null;
		double? gaugeMeters = null;
		bool electrified = false;
		bool trolleyWire = false;
		string? sidewalk = null;
		string? sidewalkLeft = null;
		string? sidewalkRight = null;
		int? lanesForward = null;
		int? lanesBackward = null;
		string? turnLanes = null;
		string? cycleway = null;
		string? cyclewayLeft = null;
		string? cyclewayRight = null;
		string? kerb = null;
		string? crossingMarkings = null;
		bool crossingIsland = false;
		bool laneMarkings = false;
		string? areaHighway = null;

		foreach ((string key, string value) in tags)
		{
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
						if (!string.IsNullOrWhiteSpace(value))
							buildingKind = value;
					}
					break;
				case AddrStreetTag:
					if (!string.IsNullOrWhiteSpace(value))
						addressStreet = value;
					break;
				case AddrHouseNumberTag:
					if (!string.IsNullOrWhiteSpace(value))
						houseNumber = value;
					break;
				case "building:part":
					if (IsNo(value))
						partExplicitlyNo = true;
					else
						isBuildingPart = true;
					break;
				case DefaultHeightTag:
					double? parsedHeight = MeasurementParser.ParseLength(value);
					if (parsedHeight is double parsedHeightValue && BuildingVerticalExtent.IsPlausibleHeight(parsedHeightValue))
					{
						featureHeight = parsedHeightValue;
						if (highwayType is not null || vegType.HasValue)
							vegHeight = parsedHeightValue;
						else
							height = parsedHeightValue;
					}
					break;
				case DefaultMinHeightTag:
				double? parsedMinHeight = MeasurementParser.ParseLength(value);
				if (parsedMinHeight is double parsedMinHeightValue && BuildingVerticalExtent.IsPlausibleHeight(parsedMinHeightValue))
					minHeight = parsedMinHeightValue;
				break;
				case DefaultLevelsTag:
					double? parsedLevels = MeasurementParser.ParseLevels(value);
					if (parsedLevels is double parsedLevelsValue && BuildingVerticalExtent.IsPlausibleLevels(parsedLevelsValue))
						levels = parsedLevelsValue;
					break;
				case "roof:shape":
					if (!string.IsNullOrWhiteSpace(value))
						roofShape = value.Trim().ToLowerInvariant();
					break;
				case "roof:height":
					double? parsedRoofHeight = MeasurementParser.ParseLength(value);
					if (parsedRoofHeight is double parsedRoofHeightValue && BuildingVerticalExtent.IsPlausibleHeight(parsedRoofHeightValue))
						roofHeight = parsedRoofHeightValue;
					break;
				case "roof:angle":
					roofAngle = MeasurementParser.ParseAngleDegrees(value);
					break;
				case "roof:direction":
					if (double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double directionDegrees))
						roofDirectionDegrees = directionDegrees;
					break;
				case "roof:orientation":
					if (!string.IsNullOrWhiteSpace(value))
						roofOrientation = value.Trim().ToLowerInvariant();
					break;
				case "roof:levels":
					double? parsedRoofLevels = MeasurementParser.ParseLevels(value);
					if (parsedRoofLevels is double parsedRoofLevelsValue && BuildingVerticalExtent.IsPlausibleLevels(parsedRoofLevelsValue))
						roofHeight ??= parsedRoofLevelsValue * BuildingVerticalExtent.DefaultFloorHeightMeters;
					break;
				case "building:min_level":
					double? parsedMinLevel = MeasurementParser.ParseLevels(value);
					if (parsedMinLevel is double parsedMinLevelValue && BuildingVerticalExtent.IsPlausibleLevels(parsedMinLevelValue))
						buildingMinLevel = parsedMinLevelValue;
					break;
				case "embankment":
					if (IsYes(value)) isEmbankment = true;
					else if (IsNo(value)) isEmbankment = false;
					break;
				case "cutting":
					if (IsYes(value)) isEmbankment = false;
					break;
				case "ele":
					elevationMeters = ParseElevation(value);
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
					if (!string.IsNullOrWhiteSpace(value))
						tunnelValue = value;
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
				case "lanes:forward":
					lanesForward = ParseLaneCount(value);
					break;
				case "lanes:backward":
					lanesBackward = ParseLaneCount(value);
					break;
				case "turn:lanes":
				case "turn:lanes:forward":
				case "turn:lanes:backward":
					if (!string.IsNullOrWhiteSpace(value))
						turnLanes = value;
					break;
				case "cycleway":
					if (!string.IsNullOrWhiteSpace(value))
						cycleway = value;
					break;
				case "cycleway:left":
					if (!string.IsNullOrWhiteSpace(value))
						cyclewayLeft = value;
					break;
				case "cycleway:right":
					if (!string.IsNullOrWhiteSpace(value))
						cyclewayRight = value;
					break;
				case "kerb":
					if (!string.IsNullOrWhiteSpace(value))
						kerb = value;
					break;
				case "crossing:markings":
					if (!string.IsNullOrWhiteSpace(value))
						crossingMarkings = value;
					break;
				case "crossing:island":
					crossingIsland = IsYes(value);
					break;
				case "lane_markings":
					laneMarkings = IsYes(value);
					break;
				case "area:highway":
				case "area:highway:crossing":
					if (!string.IsNullOrWhiteSpace(value))
						areaHighway = value;
					break;
				case SidewalkTag:
					if (!string.IsNullOrWhiteSpace(value))
						sidewalk = value;
					break;
				case SidewalkLeftTag:
					if (!string.IsNullOrWhiteSpace(value))
						sidewalkLeft = value;
					break;
				case SidewalkRightTag:
					if (!string.IsNullOrWhiteSpace(value))
						sidewalkRight = value;
					break;
				case NaturalTag:
					if (!string.IsNullOrWhiteSpace(value))
						naturalValue = value;
					if (string.Equals(value, "water", StringComparison.OrdinalIgnoreCase))
						waterValue ??= "water";
					vegType = ParseNaturalVegetation(value);
					if (vegType.HasValue)
						sourceTag = $"{NaturalTag}={value}";
					break;
				case LanduseTag:
					if (!string.IsNullOrWhiteSpace(value))
						landuseValue = value;
					vegType = ParseLanduseVegetation(value);
					if (vegType.HasValue)
						sourceTag = $"{LanduseTag}={value}";
					break;
				case SpeciesTag:
					if (!string.IsNullOrWhiteSpace(value))
						species = value;
					break;
				case WaterTag:
					if (!string.IsNullOrWhiteSpace(value))
						waterValue = value;
					break;
				case WaterwayTag:
					if (!string.IsNullOrWhiteSpace(value))
						waterwayValue = value;
					break;
				case LeisureTag:
					if (!string.IsNullOrWhiteSpace(value))
						leisureValue = value;
					break;
				case "amenity":
					if (!string.IsNullOrWhiteSpace(value))
						amenityValue = value;
					break;
				case RailwayTag:
					if (!string.IsNullOrWhiteSpace(value))
						railwayValue = value;
					break;
				case GaugeTag:
					double? parsedGauge = ParsePlainDouble(value) ?? MeasurementParser.ParseLength(value);
					if (parsedGauge is > 0)
						gaugeMeters = parsedGauge > 100 ? parsedGauge / 1000.0 : parsedGauge;
					break;
				case ElectrifiedTag:
					if (IsYes(value) || string.Equals(value.Trim(), "contact_line", StringComparison.OrdinalIgnoreCase))
						electrified = true;
					break;
				case TrolleyWireTag:
					if (IsYes(value))
						trolleyWire = true;
					break;
				case BarrierTag:
					if (!string.IsNullOrWhiteSpace(value))
						barrierValue = value;
					break;
				case BoundaryTag:
					if (!string.IsNullOrWhiteSpace(value))
						boundaryValue = value;
					break;
				case AdminLevelTag:
					if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedAdminLevel))
						adminLevel = parsedAdminLevel;
					break;
				case IndoorTag:
					if (!string.IsNullOrWhiteSpace(value))
						indoorValue = value;
					break;
				case LevelTag:
					levelValue = ParsePlainDouble(value);
					break;
				case PowerTag:
					if (!string.IsNullOrWhiteSpace(value))
						powerValue = value;
					break;
				case VoltageTag:
					voltage = ParsePlainDouble(value);
					break;
			}
		}

		var way = new WayInfo(id, nodeIds)
		{
			IsBuilding = isBuilding && !buildingExplicitlyNo,
			IsBuildingPart = isBuildingPart && !partExplicitlyNo,
			BuildingExplicitlyNo = buildingExplicitlyNo,
			PartExplicitlyNo = partExplicitlyNo,
			Height = height,
			MinHeight = minHeight,
			Levels = levels,
			BuildingKind = buildingKind,
			Name = name,
			AddressStreet = addressStreet,
			HouseNumber = houseNumber,
			RoofShape = roofShape ?? InferDefaultRoofShape(id, buildingKind, isBuildingPart, levels, height),
			RoofHeight = roofHeight,
			RoofAngleDegrees = roofAngle,
			RoofDirectionDegrees = roofDirectionDegrees,
			RoofOrientation = roofOrientation,
			MinLevel = buildingMinLevel,
			IsEmbankment = isEmbankment,
			FeatureHeight = featureHeight,
			ElevationMeters = elevationMeters,
			Tags = ToTagDictionary(tags),
			Metadata = metadata ?? OsmElementMetadata.Empty,
			Attributes = attributes ?? OsmElementEmpty.Attributes
		};
		ways.Add(way);
		waysById[id] = way;

		bool isBuildingPassage = string.Equals(tunnelValue, BuildingPassageValue, StringComparison.OrdinalIgnoreCase);

		int? effectiveLanes = lanes;
		if (effectiveLanes is null)
		{
			int combined = (lanesForward ?? 0) + (lanesBackward ?? 0);
			if (combined > 0)
				effectiveLanes = combined;
			else if (!string.IsNullOrWhiteSpace(turnLanes))
				effectiveLanes = turnLanes.Split('|', StringSplitOptions.RemoveEmptyEntries).Length;
		}

		// Build road if highway tag present (building passages become indoor corridors instead).
		// Tunnels are kept and placed below ground by MapLayout using their layer/tunnel tags.
		if (highwayType is not null && !isBuildingPassage && nodeIds.Length >= 2)
		{
			var road = new OsmRoad(id, nodeIds, highwayType, name, layer, isBridge, isTunnel, width, surface, oneway, effectiveLanes)
			{
				TunnelValue = tunnelValue,
				Sidewalk = sidewalk,
				SidewalkLeft = sidewalkLeft,
				SidewalkRight = sidewalkRight,
				IsEmbankment = isEmbankment,
				FeatureHeight = featureHeight,
				ElevationMeters = elevationMeters,
				Cycleway = cycleway,
				CyclewayLeft = cyclewayLeft,
				CyclewayRight = cyclewayRight,
				Kerb = kerb,
				CrossingMarkings = crossingMarkings,
				CrossingIsland = crossingIsland,
				LaneMarkings = laneMarkings,
				AreaHighway = areaHighway,
				TurnLanes = turnLanes,
				LanesForward = lanesForward,
				LanesBackward = lanesBackward
			};
			roads.Add(road);
		}

		if (isBuildingPassage && nodeIds.Length >= 2)
			layers.IndoorPassages.Add(new OsmIndoorPassage(id, nodeIds, width));

		// Build vegetation if applicable
		if (vegType.HasValue && nodeIds.Length >= 1)
		{
			var veg = new OsmVegetation(id, nodeIds, vegType.Value, species, vegHeight, sourceTag ?? string.Empty);
			vegetation.Add(veg);
		}

		// Water bodies: polygons (natural=water / waterway=*bank) and linear waterways.
		if (nodeIds.Length >= 2 && waterValue is not null && IsPolygonRing(nodeIds))
		{
			layers.WaterBodies.Add(new OsmWaterBody(id, OpenRing(nodeIds), waterValue, name, false, 0));
		}
		else if (nodeIds.Length >= 2 && waterwayValue is not null && LinearWaterwayTypes.Contains(waterwayValue))
		{
			double defaultWidth = waterwayValue.ToLowerInvariant() switch
			{
				"river" => 12,
				"canal" => 8,
				"ditch" or "drain" => 1.5,
				_ => 3
			};
			layers.WaterBodies.Add(new OsmWaterBody(id, nodeIds, waterwayValue, name, true, width ?? defaultWidth));
		}
		else if (nodeIds.Length >= 2 && waterwayValue is not null
			&& waterwayValue.EndsWith("_bank", StringComparison.OrdinalIgnoreCase) && IsPolygonRing(nodeIds))
		{
			layers.WaterBodies.Add(new OsmWaterBody(id, OpenRing(nodeIds), waterwayValue, name, false, 0));
		}

		// Landuse ground patches (areas not already claimed by vegetation). Parks, pitches and
		// other leisure areas and amenity grounds (parking, school) are ground surfaces too.
		if (!vegType.HasValue && IsPolygonRing(nodeIds))
		{
			string? areaKind = null;
			if (landuseValue is not null && LandusePolygonTypes.Contains(landuseValue))
				areaKind = landuseValue;
			else if (leisureValue is not null && LeisurePolygonTypes.Contains(leisureValue))
				areaKind = leisureValue;
			else if (amenityValue is not null && AreaAmenityTypes.Contains(amenityValue))
				areaKind = amenityValue;
			if (areaKind is not null)
				layers.LandusePolygons.Add(new OsmLandusePolygon(id, OpenRing(nodeIds), areaKind, name));
		}

		// Railways / tram tracks.
		if (railwayValue is not null && TrackRailwayTypes.Contains(railwayValue) && nodeIds.Length >= 2)
		{
			// Reference: RF/CIS tram gauge 1.520 m when the way carries no gauge tag.
			double? gauge = gaugeMeters ?? (string.Equals(railwayValue, "tram", StringComparison.OrdinalIgnoreCase) ? (double?)1.520 : null);
			layers.Railways.Add(new OsmRailway(id, nodeIds, railwayValue, name, gauge, electrified));
		}

		// Barriers (walls/fences) as linear features.
		if (barrierValue is not null && LinearBarrierTypes.Contains(barrierValue) && nodeIds.Length >= 2)
		{
			layers.Barriers.Add(new OsmBarrier(id, nodeIds, barrierValue, height ?? vegHeight));
		}

		// Boundaries.
		if (boundaryValue is not null && nodeIds.Length >= 2)
		{
			layers.Boundaries.Add(new OsmBoundary(id, nodeIds, boundaryValue, name, adminLevel));
		}

		// Indoor areas at their level height.
		if (indoorValue is not null && IsPolygonRing(nodeIds))
		{
			layers.IndoorAreas.Add(new OsmIndoorArea(id, OpenRing(nodeIds), indoorValue, (levelValue ?? 0) * DefaultLevelHeight));
		}

		// Power lines: explicit power=line ways and trolleybus contact wire along roads.
		if (powerValue is not null && OverheadPowerTypes.Contains(powerValue) && nodeIds.Length >= 2 && !isTunnel)
		{
			layers.PowerLines.Add(new OsmPowerLine(id, nodeIds, powerValue, voltage, 8));
		}
		else if (trolleyWire && nodeIds.Length >= 2 && highwayType is not null && !isTunnel)
		{
			layers.PowerLines.Add(new OsmPowerLine(id, nodeIds, "trolley_wire", voltage, 5.5));
		}

		// Keep unused-tag warnings away: naturalValue is retained for future layers.
		_ = naturalValue;
	}

	/// <summary>Classifies a tagged node as an exportable point feature (sign, crossing, stop, gate, pole).</summary>
	private static bool ClassifyPoint(IReadOnlyDictionary<string, string> tags, out OsmPointKind kind, out OsmLayer layer)
	{
		kind = default;
		layer = OsmLayer.Nodes;

		string Get(string key) => tags.TryGetValue(key, out string? value) ? value : string.Empty;

		switch (Get(HighwayTag))
		{
			case "traffic_signals":
				kind = OsmPointKind.TrafficSignals;
				return true;
			case "crossing":
				kind = OsmPointKind.Crossing;
				return true;
			case "give_way":
				kind = OsmPointKind.GiveWay;
				return true;
			case "stop":
				kind = OsmPointKind.StopSign;
				return true;
			case "bus_stop":
				kind = OsmPointKind.BusStop;
				layer = OsmLayer.Amenities;
				return true;
		}

		if (Get("public_transport") == "platform")
		{
			kind = OsmPointKind.BusStop;
			layer = OsmLayer.Amenities;
			return true;
		}

		switch (Get(RailwayTag))
		{
			case "tram_stop" or "station" or "halt":
				kind = OsmPointKind.TramStop;
				layer = OsmLayer.Amenities;
				return true;
			case "crossing" or "level_crossing" or "tram_level_crossing" or "tram_crossing":
				kind = OsmPointKind.RailwayCrossing;
				return true;
			case "switch":
				kind = OsmPointKind.RailwaySwitch;
				return true;
		}

		// A stop_position on a tram line is already a tram_stop; only rail/road stop positions
		// without a railway stop tag become the simple stop pole.
		if (Get("public_transport") == "stop_position")
		{
			kind = OsmPointKind.StopPosition;
			layer = OsmLayer.Amenities;
			return true;
		}

		switch (Get(BarrierTag).ToLowerInvariant())
		{
			case "bollard":
				kind = OsmPointKind.Bollard;
				layer = OsmLayer.Boundaries;
				return true;
			case "block":
				kind = OsmPointKind.Block;
				layer = OsmLayer.Boundaries;
				return true;
			case "kerb":
				kind = OsmPointKind.Kerb;
				layer = OsmLayer.Boundaries;
				return true;
		}

		if (Get(BarrierTag).Contains("gate", StringComparison.OrdinalIgnoreCase))
		{
			kind = OsmPointKind.Gate;
			layer = OsmLayer.Boundaries;
			return true;
		}

		if (Get("man_made") == "pole" || Get(PowerTag) == "pole")
		{
			kind = OsmPointKind.Pole;
			layer = OsmLayer.PowerLines;
			return true;
		}

		if (tags.ContainsKey("entrance"))
		{
			kind = OsmPointKind.Entrance;
			layer = OsmLayer.IndoorMapping;
			return true;
		}

		switch (Get("historic"))
		{
			case "memorial" or "monument":
				kind = OsmPointKind.Memorial;
				layer = OsmLayer.Amenities;
				return true;
		}

		if (Get("tourism") == "artwork")
		{
			kind = OsmPointKind.Artwork;
			layer = OsmLayer.Amenities;
			return true;
		}

		if (Get(LeisureTag) == "park")
		{
			kind = OsmPointKind.ParkSign;
			layer = OsmLayer.Amenities;
			return true;
		}

		switch (Get("amenity").ToLowerInvariant())
		{
			case "bench":
				kind = OsmPointKind.Bench;
				layer = OsmLayer.Amenities;
				return true;
			case "cafe" or "restaurant" or "pub" or "bar" or "fast_food":
				kind = OsmPointKind.Cafe;
				layer = OsmLayer.Amenities;
				return true;
			case "toilets":
				kind = OsmPointKind.Toilets;
				layer = OsmLayer.Amenities;
				return true;
			case "waste_disposal" or "waste_basket":
				kind = OsmPointKind.WasteBin;
				layer = OsmLayer.Amenities;
				return true;
			case "pharmacy" or "bureau_de_change":
				kind = OsmPointKind.ShopSign;
				layer = OsmLayer.Amenities;
				return true;
		}

		if (tags.ContainsKey("shop") || tags.ContainsKey("office"))
		{
			kind = OsmPointKind.ShopSign;
			layer = OsmLayer.Amenities;
			return true;
		}

		if (tags.ContainsKey("amenity") || tags.ContainsKey("tourism"))
		{
			kind = OsmPointKind.AmenityMarker;
			layer = OsmLayer.Amenities;
			return true;
		}

		return false;
	}

	/// <summary>True when a node-id sequence has at least three distinct nodes and can be read as a polygon ring.</summary>
	private static bool IsPolygonRing(IReadOnlyList<long> nodeIds)
	{
		if (nodeIds.Count < 3)
			return false;
		var distinct = new HashSet<long>(nodeIds);
		return distinct.Count >= 3;
	}

	/// <summary>Joins member ways of a multipolygon into closed/open rings, stitching endpoints when needed.</summary>
	private static List<long[]> JoinWayRings(IEnumerable<long> wayIds, IReadOnlyDictionary<long, WayInfo> waysById)
	{
		var segments = new List<List<long>>();
		foreach (long wayId in wayIds)
		{
			if (waysById.TryGetValue(wayId, out WayInfo? way) && way.NodeIds.Length >= 2)
				segments.Add(new List<long>(way.NodeIds));
		}

		var rings = new List<long[]>();
		while (segments.Count > 0)
		{
			List<long> ring = segments[0];
			segments.RemoveAt(0);
			if (ring[0] == ring[^1])
			{
				if (ring.Count >= 3)
					rings.Add(ring.ToArray());
				continue;
			}

			bool extended = true;
			while (extended && segments.Count > 0)
			{
				extended = false;
				for (int i = 0; i < segments.Count; i++)
				{
					List<long> segment = segments[i];
					if (segment[0] == ring[^1])
					{
						ring.AddRange(segment.Skip(1));
					}
					else if (segment[^1] == ring[^1])
					{
						for (int j = segment.Count - 2; j >= 0; j--)
							ring.Add(segment[j]);
					}
					else if (segment[0] == ring[0])
					{
						ring.InsertRange(0, segment.Take(segment.Count - 1).Reverse());
					}
					else if (segment[^1] == ring[0])
					{
						ring.InsertRange(0, segment.Take(segment.Count - 1));
					}
					else
					{
						continue;
					}
					segments.RemoveAt(i);
					extended = true;
					break;
				}
				if (ring[0] == ring[^1])
					break;
			}

			if (ring.Count >= 3)
				rings.Add(ring.ToArray());
		}
		return rings;
	}

	/// <summary>Returns the open ring (closing node removed, consecutive duplicates collapsed) for polygon ways.</summary>
	private static long[] OpenRing(IReadOnlyList<long> nodeIds)
	{
		var ring = new List<long>(nodeIds.Count);
		foreach (long nodeId in nodeIds)
		{
			if (ring.Count == 0 || ring[^1] != nodeId)
				ring.Add(nodeId);
		}
		if (ring.Count > 1 && ring[0] == ring[^1])
			ring.RemoveAt(ring.Count - 1);
		return ring.ToArray();
	}

	private static double? ParsePlainDouble(string value)
	{
		return double.TryParse(value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
			&& double.IsFinite(parsed)
			? parsed
			: null;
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

	private static double? ParseElevation(string value) => MeasurementParser.ParseLength(value);

	private static OsmBuilding? TryBuildBuilding(
		WayInfo way,
		Dictionary<long, OsmNode> nodes,
		List<string> warnings,
		IReadOnlyList<long[]>? innerRings = null)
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
		double height = BuildingVerticalExtent.ResolveTaggedHeight(way.Height, way.Levels, way.BuildingKind);
		if (height <= 0 || !double.IsFinite(height))
			height = DefaultLevelHeight;

		double minHeight = way.MinHeight ?? 0;
		if (!double.IsFinite(minHeight) || minHeight < 0)
			minHeight = 0;
		// building:min_level is a floor offset above ground; OSM renderers read it as
		// min_level * level height when no min_height is given.
		if (minHeight <= 0 && way.MinLevel is > 0 and double minLevel)
			minHeight = minLevel * BuildingVerticalExtent.FloorHeightMeters(way.BuildingKind);
		if (minHeight >= height)
		{
			warnings.Add($"Building way {way.Id} has min_height >= height; using min_height 0.");
			minHeight = 0;
		}

		var validInner = new List<long[]>();
		if (innerRings is { Count: > 0 })
		{
			foreach (long[] inner in innerRings)
			{
				long[] opened = OpenRing(inner);
				if (opened.Length >= 3 && opened.All(nodes.ContainsKey))
					validInner.Add(opened);
			}
		}

		return new OsmBuilding(way.Id, ring.ToArray(), height, minHeight, levels, way.IsBuildingPart)
		{
			InnerNodeIds = validInner,
			BuildingKind = way.BuildingKind,
			Name = way.Name,
			AddressStreet = way.AddressStreet,
			HouseNumber = way.HouseNumber,
			RoofShape = way.RoofShape,
			RoofHeight = way.RoofHeight,
			RoofAngleDegrees = way.RoofAngleDegrees,
			RoofDirectionDegrees = way.RoofDirectionDegrees,
			RoofOrientation = way.RoofOrientation,
			MinLevel = way.MinLevel,
			HasExplicitHeight = way.Height is not null,
			HasExplicitLevels = way.Levels is not null
		};
	}

	private static string? InferDefaultRoofShape(long id, string? buildingKind, bool isBuildingPart, double? levels, double? height)
	{
		if (isBuildingPart || string.IsNullOrWhiteSpace(buildingKind))
			return null;

		string kind = buildingKind.Trim().ToLowerInvariant();
		bool tall = height is > 15.0 || levels is > 4.0;
		if (kind == "apartments" && tall)
		{
			// Arnis apartment roll: mostly flat, some hipped, a few mansard.
			int roll = (int)(Math.Abs(id) % 100);
			return roll < 45 ? null : roll < 80 ? "hipped" : "mansard";
		}

		if (tall)
			return null;

		return kind switch
		{
			"apartments" or "residential" or "house" or "detached" or "semidetached_house" or "terrace"
				or "bungalow" or "villa" or "cabin" or "hut" or "farm" or "farm_auxiliary"
				or "barn" or "stable" or "cowshed" or "sty" or "sheepfold" => "gabled",
			_ => null
		};
	}

	/// <summary>
	/// Interprets every parsed relation once all ways and nodes are known. Relations may
	/// reference other relations, so nested members are resolved recursively with cycle
	/// protection. Unknown or non-geometric relation types are still retained verbatim on
	/// <see cref="OsmMap.Relations"/>.
	/// </summary>
	private static void ProcessRelations(ParsedOsm parsed)
	{
		if (parsed.Relations.Count == 0)
			return;

		var byId = new Dictionary<long, OsmRelation>();
		int duplicateIds = 0;
		foreach (OsmRelation relation in parsed.Relations)
		{
			if (!byId.ContainsKey(relation.Id))
				byId[relation.Id] = relation;
			else
				duplicateIds++;
		}
		if (duplicateIds > 0)
			parsed.Warnings.Add($"Kept the first of {duplicateIds} duplicate relation id(s).");

		var processed = new HashSet<long>();
		foreach (OsmRelation relation in byId.Values)
			ProcessRelation(relation, byId, processed, new HashSet<long>(), parsed);
	}

	private static void ProcessRelation(
		OsmRelation relation,
		IReadOnlyDictionary<long, OsmRelation> relationsById,
		HashSet<long> processed,
		HashSet<long> visiting,
		ParsedOsm parsed)
	{
		if (processed.Contains(relation.Id))
			return;
		if (!visiting.Add(relation.Id))
		{
			parsed.Layers.RelationWarnings.Add($"Relation {relation.Id} contains a cyclic member reference; skipped.");
			return;
		}

		// Make nested relations ready first (their own geometry, if any, is created once).
		foreach (OsmRelationMember member in relation.Members)
		{
			if (member.Type == OsmElementType.Relation
				&& relationsById.TryGetValue(member.Ref, out OsmRelation? child))
			{
				ProcessRelation(child, relationsById, processed, visiting, parsed);
			}
		}

		Dictionary<string, string> tags = new(relation.Tags, StringComparer.Ordinal);
		string type = relation.Type ?? string.Empty;
		LayerCollections layers = parsed.Layers;
		string GetTag(string key) => tags.TryGetValue(key, out string? value) ? value : string.Empty;

		switch (type)
		{
			case "building":
			{
				long? outlineId = null;
				var partIds = new List<long>();
				foreach (OsmRelationMember member in relation.Members)
				{
					if (member.Type != OsmElementType.Way)
						continue;
					if (member.Role == "outline")
						outlineId = member.Ref;
					else if (member.Role == "part")
						partIds.Add(member.Ref);
				}
				parsed.BuildingRelations.Add(new BuildingRelation(outlineId, partIds));
				break;
			}
			case "multipolygon":
			{
				var outer = new List<long>();
				var inner = new List<long>();
				CollectMultipolygonMemberWays(relation, "outer", relationsById, outer, new HashSet<long> { relation.Id });
				CollectMultipolygonMemberWays(relation, "inner", relationsById, inner, new HashSet<long> { relation.Id });
				if (outer.Count == 0 && inner.Count == 0)
					break;

				if (tags.ContainsKey("building") && !IsNo(GetTag("building")))
				{
					parsed.MultipolygonBuildings.Add(new MultipolygonBuilding(
						outer,
						inner,
						MeasurementParser.ParseLength(GetTag(DefaultHeightTag)),
						MeasurementParser.ParseLength(GetTag(DefaultMinHeightTag)),
						MeasurementParser.ParseLevels(GetTag(DefaultLevelsTag)),
						GetTag("building") is { Length: > 0 } kind ? kind : null,
						GetTag(NameTag) is { Length: > 0 } relName ? relName : null,
						GetTag(AddrStreetTag) is { Length: > 0 } street ? street : null,
						GetTag(AddrHouseNumberTag) is { Length: > 0 } house ? house : null,
						GetTag("roof:shape") is { Length: > 0 } roofShape ? roofShape.Trim().ToLowerInvariant() : null,
						MeasurementParser.ParseLength(GetTag("roof:height")),
						MeasurementParser.ParseAngleDegrees(GetTag("roof:angle")),
						MeasurementParser.ParseLength(GetTag("roof:direction")),
						GetTag("roof:orientation") is { Length: > 0 } roofOrientation ? roofOrientation.Trim().ToLowerInvariant() : null,
						MeasurementParser.ParseLevels(GetTag("roof:levels")),
						MeasurementParser.ParseLevels(GetTag("building:min_level"))));
					break;
				}

				string waterType = GetTag(WaterTag);
				if (waterType.Length == 0 && string.Equals(GetTag(NaturalTag), "water", StringComparison.OrdinalIgnoreCase))
					waterType = "water";
				string waterway = GetTag(WaterwayTag);
				if (waterType.Length == 0 && waterway.EndsWith("_bank", StringComparison.OrdinalIgnoreCase))
					waterType = waterway;
				if (waterType.Length > 0 && outer.Count > 0)
				{
					parsed.MultipolygonWaters.Add(new MultipolygonWater(
						relation.Id,
						outer,
						inner,
						waterType,
						GetTag(NameTag) is { Length: > 0 } waterName ? waterName : null));
					break;
				}

				if (AddMultipolygonArea(relation, outer, inner, tags, parsed))
					break;

				if (inner.Count > 0)
					layers.RelationWarnings.Add($"Multipolygon relation {relation.Id} has inner rings; holes are not cut out yet (outer member ways are still imported).");
				break;
			}
			case "route":
			{
				string routeType = GetTag("route");
				if (routeType.Length == 0)
					routeType = "route";
				var wayIds = new List<long>();
				CollectRouteMemberWays(relation, relationsById, wayIds, new HashSet<long> { relation.Id });
				if (wayIds.Count > 0)
				{
					layers.Routes.Add(new OsmRoute(
						relation.Id,
						GetTag("ref") is { Length: > 0 } routeRef ? routeRef : null,
						GetTag(NameTag) is { Length: > 0 } routeName ? routeName : null,
						routeType,
						wayIds.ToArray()));
				}
				break;
			}
			case "restriction":
			{
				string restriction = GetTag("restriction");
				long? viaNode = null;
				foreach (OsmRelationMember member in relation.Members)
				{
					if (member.Type == OsmElementType.Node && member.Role == "via")
					{
						viaNode = member.Ref;
						break;
					}
				}
				if (viaNode is long via && restriction.Length > 0)
					layers.Restrictions.Add(new OsmRestriction(relation.Id, via, restriction));
				break;
			}
			case "boundary":
			{
				string boundaryType = GetTag(BoundaryTag);
				if (boundaryType.Length == 0)
					boundaryType = "administrative";
				int? adminLevel = int.TryParse(GetTag(AdminLevelTag), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedLevel)
					? parsedLevel
					: null;
				string? boundaryName = GetTag(NameTag) is { Length: > 0 } relBoundaryName ? relBoundaryName : null;
				var wayIds = new List<long>();
				CollectRelationMemberWays(relation, relationsById, wayIds, new HashSet<long> { relation.Id });
				if (wayIds.Count > 0)
					layers.PendingBoundaryRelations.Add((relation.Id, wayIds.ToArray(), boundaryType, boundaryName, adminLevel));
				break;
			}
		}

		visiting.Remove(relation.Id);
		processed.Add(relation.Id);
	}

	private static void CollectMultipolygonMemberWays(
		OsmRelation relation,
		string role,
		IReadOnlyDictionary<long, OsmRelation> relationsById,
		List<long> target,
		HashSet<long> visitedRelations)
	{
		foreach (OsmRelationMember member in relation.Members)
		{
			bool roleMatches = member.Role == role || (role == "outer" && member.Role.Length == 0);
			if (member.Type == OsmElementType.Way)
			{
				if (roleMatches)
					target.Add(member.Ref);
			}
			else if (member.Type == OsmElementType.Relation)
			{
				// A nested relation may inherit the parent's role when its member role is empty.
				if ((roleMatches || member.Role.Length == 0)
					&& relationsById.TryGetValue(member.Ref, out OsmRelation? child)
					&& visitedRelations.Add(child.Id))
				{
					CollectMultipolygonMemberWays(child, role, relationsById, target, visitedRelations);
				}
			}
		}
	}

	private static void CollectRelationMemberWays(
		OsmRelation relation,
		IReadOnlyDictionary<long, OsmRelation> relationsById,
		List<long> target,
		HashSet<long> visitedRelations)
	{
		foreach (OsmRelationMember member in relation.Members)
		{
			if (member.Type == OsmElementType.Way)
			{
				target.Add(member.Ref);
			}
			else if (member.Type == OsmElementType.Relation
				&& relationsById.TryGetValue(member.Ref, out OsmRelation? child)
				&& visitedRelations.Add(child.Id))
			{
				CollectRelationMemberWays(child, relationsById, target, visitedRelations);
			}
		}
	}

	private static void CollectRouteMemberWays(
		OsmRelation relation,
		IReadOnlyDictionary<long, OsmRelation> relationsById,
		List<long> target,
		HashSet<long> visitedRelations)
	{
		foreach (OsmRelationMember member in relation.Members)
		{
			if (member.Type == OsmElementType.Way)
			{
				if (member.Role.Length == 0 || member.Role is "forward" or "backward")
					target.Add(member.Ref);
			}
			else if (member.Type == OsmElementType.Relation
				&& relationsById.TryGetValue(member.Ref, out OsmRelation? child)
				&& visitedRelations.Add(child.Id))
			{
				CollectRouteMemberWays(child, relationsById, target, visitedRelations);
			}
		}
	}

	/// <summary>
	/// Imports a non-building, non-water multipolygon as vegetation or landuse areas,
	/// including inner rings as holes. Returns false when the tags match no area layer.
	/// </summary>
	private static bool AddMultipolygonArea(
		OsmRelation relation,
		List<long> outerWayIds,
		List<long> innerWayIds,
		Dictionary<string, string> tags,
		ParsedOsm parsed)
	{
		string GetTag(string key) => tags.TryGetValue(key, out string? value) ? value : string.Empty;

		var outerRings = new List<long[]>();
		foreach (long[] ring in JoinWayRings(outerWayIds, parsed.WaysById))
		{
			long[] opened = OpenRing(ring);
			if (opened.Length >= 3 && opened.All(parsed.Nodes.ContainsKey))
				outerRings.Add(opened);
		}
		if (outerRings.Count == 0)
			return false;

		var innerRings = new List<long[]>();
		foreach (long[] ring in JoinWayRings(innerWayIds, parsed.WaysById))
		{
			long[] opened = OpenRing(ring);
			if (opened.Length >= 3 && opened.All(parsed.Nodes.ContainsKey))
				innerRings.Add(opened);
		}

		string name = GetTag(NameTag);
		string? species = GetTag(SpeciesTag) is { Length: > 0 } s ? s : null;

		// Vegetation (wood/forest/grass/scree/...).
		VegetationType? vegType = null;
		string sourceTag = string.Empty;
		string natural = GetTag(NaturalTag);
		if (natural.Length > 0)
		{
			vegType = ParseNaturalVegetation(natural);
			if (vegType.HasValue)
				sourceTag = $"{NaturalTag}={natural}";
		}
		if (!vegType.HasValue && tags.ContainsKey(LanduseTag))
		{
			string landuse = GetTag(LanduseTag);
			vegType = ParseLanduseVegetation(landuse);
			if (vegType.HasValue)
				sourceTag = $"{LanduseTag}={landuse}";
			else if (landuse.Length > 0)
			{
				AddLanduseRelationRings(relation.Id, outerRings, innerRings, landuse, name, parsed.Nodes, parsed.Layers.LandusePolygons);
				return true;
			}
		}
		if (vegType.HasValue)
		{
			double? vegHeight = MeasurementParser.ParseLength(GetTag(DefaultHeightTag));
			for (int i = 0; i < outerRings.Count; i++)
			{
				long areaId = i == 0 ? relation.Id : unchecked(relation.Id * 1000L + i);
				var veg = new OsmVegetation(areaId, outerRings[i], vegType.Value, species, vegHeight, sourceTag)
				{
					InnerNodeIds = ContainedInnerRings(outerRings[i], innerRings, parsed.Nodes)
				};
				parsed.WayVegetation.Add(veg);
			}
			return true;
		}

		// Other natural or leisure areas.
		if (natural.Length > 0 && !string.Equals(natural, "water", StringComparison.OrdinalIgnoreCase))
		{
			AddLanduseRelationRings(relation.Id, outerRings, innerRings, natural, name, parsed.Nodes, parsed.Layers.LandusePolygons);
			return true;
		}
		string leisure = GetTag("leisure");
		if (leisure.Length > 0)
		{
			AddLanduseRelationRings(relation.Id, outerRings, innerRings, leisure, name, parsed.Nodes, parsed.Layers.LandusePolygons);
			return true;
		}
		string amenity = GetTag("amenity");
		if (amenity.Length > 0 && AreaAmenityTypes.Contains(amenity))
		{
			AddLanduseRelationRings(relation.Id, outerRings, innerRings, amenity, name, parsed.Nodes, parsed.Layers.LandusePolygons);
			return true;
		}

		return false;
	}

	private static bool RingContainsRing(long[] outerRing, long[] innerRing, IReadOnlyDictionary<long, OsmNode> nodes)
	{
		if (innerRing.Length == 0 || !nodes.TryGetValue(innerRing[0], out OsmNode? point))
			return false;
		return PointInRing(outerRing, point.Lat, point.Lon, nodes);
	}

	private static bool PointInRing(long[] ring, double lat, double lon, IReadOnlyDictionary<long, OsmNode> nodes)
	{
		bool inside = false;
		int count = ring.Length;
		for (int i = 0, j = count - 1; i < count; j = i++)
		{
			if (!nodes.TryGetValue(ring[i], out OsmNode? a) || !nodes.TryGetValue(ring[j], out OsmNode? b))
				return false;
			if ((a.Lon > lon) != (b.Lon > lon))
			{
				double crossLat = (b.Lat - a.Lat) * (lon - a.Lon) / (b.Lon - a.Lon) + a.Lat;
				if (lat < crossLat)
					inside = !inside;
			}
		}
		return inside;
	}

	private static void AddLanduseRelationRings(
		long relationId,
		List<long[]> outerRings,
		List<long[]> innerRings,
		string landuse,
		string name,
		IReadOnlyDictionary<long, OsmNode> nodes,
		List<OsmLandusePolygon> polygons)
	{
		for (int i = 0; i < outerRings.Count; i++)
		{
			long areaId = i == 0 ? relationId : unchecked(relationId * 1000L + i);
			polygons.Add(new OsmLandusePolygon(areaId, outerRings[i], landuse, name)
			{
				InnerNodeIds = ContainedInnerRings(outerRings[i], innerRings, nodes)
			});
		}
	}

	/// <summary>Returns only the inner rings geometrically contained by the given outer ring.</summary>
	private static List<long[]> ContainedInnerRings(
		long[] outerRing,
		List<long[]> innerRings,
		IReadOnlyDictionary<long, OsmNode> nodes)
	{
		var contained = new List<long[]>();
		foreach (long[] innerRing in innerRings)
		{
			if (RingContainsRing(outerRing, innerRing, nodes))
				contained.Add(innerRing);
		}
		return contained;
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

	private static int? ParseLaneCount(string value)
	{
		if (int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int count)
			&& count is > 0 and <= 100)
			return count;
		return null;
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

	internal sealed class WayInfo
	{
		public WayInfo(long id, long[] nodeIds)
		{
			Id = id;
			NodeIds = nodeIds;
		}

		public long Id { get; }
		public long[] NodeIds { get; }
		public bool IsBuilding { get; set; }
		public bool IsBuildingPart { get; init; }
		public bool BuildingExplicitlyNo { get; init; }
		public bool PartExplicitlyNo { get; init; }
		public double? Height { get; set; }
		public double? MinHeight { get; set; }
		public double? Levels { get; set; }
		public string? BuildingKind { get; set; }
		public string? Name { get; set; }
		public string? AddressStreet { get; init; }
		public string? HouseNumber { get; init; }
		public string? RoofShape { get; set; }
		public double? RoofHeight { get; set; }
		public double? RoofAngleDegrees { get; set; }
		public double? RoofDirectionDegrees { get; set; }
		public string? RoofOrientation { get; set; }
		public double? MinLevel { get; set; }
		public bool? IsEmbankment { get; set; }
		public double? FeatureHeight { get; set; }
		public double? ElevationMeters { get; set; }
		public IReadOnlyDictionary<string, string> Tags { get; init; } = OsmElementEmpty.Tags;
		public OsmElementMetadata Metadata { get; init; } = OsmElementMetadata.Empty;
		public IReadOnlyDictionary<string, string> Attributes { get; init; } = OsmElementEmpty.Attributes;
	}

	/// <summary>Collections populated while parsing layered way/relation features.</summary>
	internal sealed class LayerCollections
	{
		public List<OsmWaterBody> WaterBodies { get; } = new();
		public List<OsmLandusePolygon> LandusePolygons { get; } = new();
		public List<OsmRailway> Railways { get; } = new();
		public List<OsmBarrier> Barriers { get; } = new();
		public List<OsmPowerLine> PowerLines { get; } = new();
		public List<OsmBoundary> Boundaries { get; } = new();
		public List<OsmRoute> Routes { get; } = new();
		public List<OsmRestriction> Restrictions { get; } = new();
		public List<OsmIndoorPassage> IndoorPassages { get; } = new();
		public List<OsmIndoorArea> IndoorAreas { get; } = new();
		public List<string> RelationWarnings { get; } = new();
		/// <summary>Boundary relations expanded to full ways after all ways are known.</summary>
		public List<(long RelationId, long[] WayIds, string Type, string? Name, int? AdminLevel)> PendingBoundaryRelations { get; } = new();
	}

	internal sealed record BuildingRelation(long? OutlineId, List<long> PartIds);

	/// <summary>A multipolygon building relation whose outer ways become the building footprint.</summary>
	internal sealed record MultipolygonBuilding(
		List<long> OuterWayIds,
		List<long> InnerWayIds,
		double? Height,
		double? MinHeight,
		double? Levels,
		string? BuildingKind,
		string? Name,
		string? AddressStreet,
		string? HouseNumber,
		string? RoofShape,
		double? RoofHeight,
		double? RoofAngleDegrees = null,
		double? RoofDirectionDegrees = null,
		string? RoofOrientation = null,
		double? RoofLevels = null,
		double? MinLevel = null);

	internal sealed record MultipolygonWater(long Id, List<long> OuterWayIds, List<long> InnerWayIds, string WaterType, string? Name);
}
