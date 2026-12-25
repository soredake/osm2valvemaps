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

		// Second pass: collect vegetation and point features from tagged nodes.
		var nodeVegetation = new List<OsmVegetation>();
		var pointFeatures = new List<OsmPointFeature>();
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
			var tags = new Dictionary<string, string>(StringComparer.Ordinal);

			foreach (XElement child in element.Elements())
			{
				if (child.Name.LocalName != "tag")
					continue;

				string key = child.Attribute("k")?.Value ?? string.Empty;
				string value = child.Attribute("v")?.Value ?? string.Empty;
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
			}

			if (vegType.HasValue)
			{
				var veg = new OsmVegetation(id, [id], vegType.Value, species, vegHeight, sourceTag ?? string.Empty);
				nodeVegetation.Add(veg);
			}

			if (nodes.ContainsKey(id) && ClassifyPoint(tags, out OsmPointKind kind, out OsmLayer layer))
			{
				pointFeatures.Add(new OsmPointFeature(
					id,
					id,
					kind,
					layer,
					tags.TryGetValue(NameTag, out string? pointName) ? pointName : null,
					tags.TryGetValue(TrafficSignalsDirectionTag, out string? dir1) ? dir1
						: tags.TryGetValue(DirectionTag, out string? dir2) ? dir2 : null));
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
		var multipolygonBuildings = new List<MultipolygonBuilding>();
		var layers = new LayerCollections();
		var roads = new List<OsmRoad>();
		var vegetation = new List<OsmVegetation>();

		foreach (XElement element in root.Elements())
		{
			switch (element.Name.LocalName)
			{
				case "way":
					ParseWay(element, ways, waysById, warnings, roads, vegetation, nodes, layers);
					break;
				case "relation":
					BuildingRelation? relation = ParseBuildingRelation(element);
					if (relation is not null)
						buildingRelations.Add(relation);
					else
						ParseLayerRelation(element, layers, multipolygonBuildings);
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

		// Multipolygon buildings: outer ways inherit the relation's building tags.
		var multipolygonInnerIds = new HashSet<long>();
		var innerRingsByOuter = new Dictionary<long, List<long[]>>();
		foreach (MultipolygonBuilding multipolygon in multipolygonBuildings)
		{
			var innerRings = new List<long[]>();
			foreach (long innerId in multipolygon.InnerWayIds)
			{
				if (waysById.TryGetValue(innerId, out WayInfo? innerRing))
					innerRings.Add(innerRing.NodeIds.ToArray());
			}

			foreach (long outerId in multipolygon.OuterWayIds)
			{
				if (!waysById.TryGetValue(outerId, out WayInfo? outer))
					continue;
				outer.IsBuilding = true;
				outer.Height ??= multipolygon.Height;
				outer.MinHeight ??= multipolygon.MinHeight;
				outer.Levels ??= multipolygon.Levels;
				outer.BuildingKind ??= multipolygon.BuildingKind;
				outer.Name ??= multipolygon.Name;
				relationPartIds.Add(outerId);

				if (innerRings.Count > 0)
				{
					if (!innerRingsByOuter.TryGetValue(outerId, out List<long[]>? list))
						innerRingsByOuter[outerId] = list = new List<long[]>();
					list.AddRange(innerRings);
				}
			}
			foreach (long innerId in multipolygon.InnerWayIds)
				multipolygonInnerIds.Add(innerId);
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
			layers.RelationWarnings);
	}

	private static void ParseWay(XElement element, List<WayInfo> ways, Dictionary<long, WayInfo> waysById, List<string> warnings, List<OsmRoad> roads, List<OsmVegetation> vegetation, Dictionary<long, OsmNode> nodes, LayerCollections layers)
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
			Levels = levels,
			BuildingKind = buildingKind,
			Name = name,
			AddressStreet = addressStreet,
			HouseNumber = houseNumber
		};
		ways.Add(way);
		waysById[id] = way;

		bool isBuildingPassage = string.Equals(tunnelValue, BuildingPassageValue, StringComparison.OrdinalIgnoreCase);

		// Build road if highway tag present (building passages become indoor corridors instead)
		if (highwayType is not null && !isBuildingPassage && nodeIds.Count >= 2)
		{
			var road = new OsmRoad(id, nodeIds.ToArray(), highwayType, name, layer, isBridge, isTunnel, width, surface, oneway, lanes)
			{
				TunnelValue = tunnelValue
			};
			roads.Add(road);
		}

		if (isBuildingPassage && nodeIds.Count >= 2)
			layers.IndoorPassages.Add(new OsmIndoorPassage(id, nodeIds.ToArray(), width));

		// Build vegetation if applicable
		if (vegType.HasValue && nodeIds.Count >= 1)
		{
			var veg = new OsmVegetation(id, nodeIds.ToArray(), vegType.Value, species, vegHeight, sourceTag ?? string.Empty);
			vegetation.Add(veg);
		}

		// Water bodies: polygons (natural=water / waterway=*bank) and linear waterways.
		if (nodeIds.Count >= 2 && waterValue is not null && IsPolygonRing(nodeIds))
		{
			layers.WaterBodies.Add(new OsmWaterBody(id, OpenRing(nodeIds), waterValue, name, false, 0));
		}
		else if (nodeIds.Count >= 2 && waterwayValue is not null && LinearWaterwayTypes.Contains(waterwayValue))
		{
			double defaultWidth = waterwayValue.ToLowerInvariant() switch
			{
				"river" => 12,
				"canal" => 8,
				"ditch" or "drain" => 1.5,
				_ => 3
			};
			layers.WaterBodies.Add(new OsmWaterBody(id, nodeIds.ToArray(), waterwayValue, name, true, width ?? defaultWidth));
		}
		else if (nodeIds.Count >= 2 && waterwayValue is not null
			&& waterwayValue.EndsWith("_bank", StringComparison.OrdinalIgnoreCase) && IsPolygonRing(nodeIds))
		{
			layers.WaterBodies.Add(new OsmWaterBody(id, OpenRing(nodeIds), waterwayValue, name, false, 0));
		}

		// Landuse ground patches (areas not already claimed by vegetation).
		if (!vegType.HasValue && landuseValue is not null && LandusePolygonTypes.Contains(landuseValue) && IsPolygonRing(nodeIds))
		{
			layers.LandusePolygons.Add(new OsmLandusePolygon(id, OpenRing(nodeIds), landuseValue, name));
		}

		// Railways / tram tracks.
		if (railwayValue is not null && TrackRailwayTypes.Contains(railwayValue) && nodeIds.Count >= 2)
		{
			double? gauge = gaugeMeters ?? (string.Equals(railwayValue, "tram", StringComparison.OrdinalIgnoreCase) ? (double?)1.524 : null);
			layers.Railways.Add(new OsmRailway(id, nodeIds.ToArray(), railwayValue, name, gauge, electrified));
		}

		// Barriers (walls/fences) as linear features.
		if (barrierValue is not null && LinearBarrierTypes.Contains(barrierValue) && nodeIds.Count >= 2)
		{
			layers.Barriers.Add(new OsmBarrier(id, nodeIds.ToArray(), barrierValue, height ?? vegHeight));
		}

		// Boundaries.
		if (boundaryValue is not null && nodeIds.Count >= 2)
		{
			layers.Boundaries.Add(new OsmBoundary(id, nodeIds.ToArray(), boundaryValue, name, adminLevel));
		}

		// Indoor areas at their level height.
		if (indoorValue is not null && IsPolygonRing(nodeIds))
		{
			layers.IndoorAreas.Add(new OsmIndoorArea(id, OpenRing(nodeIds), indoorValue, (levelValue ?? 0) * DefaultLevelHeight));
		}

		// Power lines: explicit power=line ways and trolleybus contact wire along roads.
		if (powerValue is not null && OverheadPowerTypes.Contains(powerValue) && nodeIds.Count >= 2 && !isTunnel)
		{
			layers.PowerLines.Add(new OsmPowerLine(id, nodeIds.ToArray(), powerValue, voltage, 8));
		}
		else if (trolleyWire && nodeIds.Count >= 2 && highwayType is not null && !isTunnel)
		{
			layers.PowerLines.Add(new OsmPowerLine(id, nodeIds.ToArray(), "trolley_wire", voltage, 5.5));
		}

		// Keep unused-tag warnings away: naturalValue/leisureValue are retained for future layers.
		_ = naturalValue;
		_ = leisureValue;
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
			HouseNumber = way.HouseNumber
		};
	}

	/// <summary>
	/// Parses non-building relations: multipolygon buildings, public-transport routes,
	/// turn restrictions and boundary relations. Other relation types (associatedStreet,
	/// stop areas, route masters) are built from their member ways/nodes directly.
	/// </summary>
	private static void ParseLayerRelation(XElement element, LayerCollections layers, List<MultipolygonBuilding> multipolygonBuildings)
	{
		if (!TryParseLong(element.Attribute("id")?.Value, out long id))
			return;

		string? type = null;
		var tags = new Dictionary<string, string>(StringComparer.Ordinal);
		var memberWays = new List<(long Ref, string Role)>();
		long? viaNode = null;

		foreach (XElement child in element.Elements())
		{
			switch (child.Name.LocalName)
			{
				case "tag":
					string key = child.Attribute("k")?.Value ?? string.Empty;
					string value = child.Attribute("v")?.Value ?? string.Empty;
					if (key.Length > 0)
						tags[key] = value;
					if (key == "type")
						type = value;
					break;
				case "member":
					string memberType = child.Attribute("type")?.Value ?? string.Empty;
					string role = child.Attribute("role")?.Value ?? string.Empty;
					if (!TryParseLong(child.Attribute("ref")?.Value, out long refId))
						break;
					if (memberType == "way")
						memberWays.Add((refId, role));
					else if (memberType == "node" && role == "via")
						viaNode = refId;
					break;
			}
		}

		string GetTag(string key) => tags.TryGetValue(key, out string? value) ? value : string.Empty;

		switch (type)
		{
			case "multipolygon":
			{
				var outer = memberWays.Where(m => m.Role == "outer").Select(m => m.Ref).ToList();
				var inner = memberWays.Where(m => m.Role == "inner").Select(m => m.Ref).ToList();
				if (tags.ContainsKey("building") && !IsNo(GetTag("building")))
				{
					multipolygonBuildings.Add(new MultipolygonBuilding(
						outer,
						inner,
						MeasurementParser.ParseLength(GetTag(DefaultHeightTag)),
						MeasurementParser.ParseLength(GetTag(DefaultMinHeightTag)),
						MeasurementParser.ParseLevels(GetTag(DefaultLevelsTag)),
						GetTag("building") is { Length: > 0 } kind ? kind : null,
						GetTag(NameTag) is { Length: > 0 } relName ? relName : null,
						GetTag(AddrStreetTag) is { Length: > 0 } street ? street : null,
						GetTag(AddrHouseNumberTag) is { Length: > 0 } house ? house : null));
				}
				else if (inner.Count > 0)
				{
					layers.RelationWarnings.Add($"Multipolygon relation {id} has inner rings; holes are not cut out yet (outer member ways are still imported).");
				}
				break;
			}
			case "route":
			{
				string routeType = GetTag("route");
				if (routeType.Length == 0)
					routeType = "route";
				if (string.Equals(routeType, "route_master", StringComparison.OrdinalIgnoreCase))
					break;
				var wayIds = memberWays
					.Where(m => m.Role.Length == 0 || m.Role is "forward" or "backward")
					.Select(m => m.Ref)
					.ToArray();
				if (wayIds.Length > 0)
				{
					layers.Routes.Add(new OsmRoute(
						id,
						GetTag("ref") is { Length: > 0 } routeRef ? routeRef : null,
						GetTag(NameTag) is { Length: > 0 } routeName ? routeName : null,
						routeType,
						wayIds));
				}
				break;
			}
			case "restriction":
			{
				string restriction = GetTag("restriction");
				if (viaNode is long via && restriction.Length > 0)
					layers.Restrictions.Add(new OsmRestriction(id, via, restriction));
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
				var wayIds = memberWays.Select(m => m.Ref).ToArray();
				if (wayIds.Length > 0)
					layers.PendingBoundaryRelations.Add((id, wayIds, boundaryType, boundaryName, adminLevel));
				break;
			}
		}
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
	}

	/// <summary>Collections populated while parsing layered way/relation features.</summary>
	private sealed class LayerCollections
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

	private sealed record BuildingRelation(long? OutlineId, List<long> PartIds);

	/// <summary>A multipolygon building relation whose outer ways become the building footprint.</summary>
	private sealed record MultipolygonBuilding(
		List<long> OuterWayIds,
		List<long> InnerWayIds,
		double? Height,
		double? MinHeight,
		double? Levels,
		string? BuildingKind,
		string? Name,
		string? AddressStreet,
		string? HouseNumber);
}
