namespace Osm2ValveMaps.Core;

/// <summary>OSM primitive kinds. Node and way IDs share one numeric pool with relations only by coincidence; references are typed.</summary>
public enum OsmElementType
{
	Node,
	Way,
	Relation
}

/// <summary>
/// Editing provenance attached to an OSM primitive. Every field is optional because plain
/// extracts often omit metadata, while API and history files carry it.
/// </summary>
public sealed record OsmElementMetadata
{
	public static OsmElementMetadata Empty { get; } = new();

	/// <summary>Version attribute (monotonically increasing per primitive).</summary>
	public int? Version { get; init; }

	/// <summary>Timestamp attribute.</summary>
	public DateTimeOffset? Timestamp { get; init; }

	/// <summary>Changeset attribute.</summary>
	public long? Changeset { get; init; }

	/// <summary>User attribute (display name).</summary>
	public string? User { get; init; }

	/// <summary>Numeric user id (uid attribute).</summary>
	public long? Uid { get; init; }

	/// <summary>Visibility flag; false marks a deleted history version.</summary>
	public bool? Visible { get; init; }

	/// <summary>True when an osmChange action marks this element as deleted.</summary>
	public bool IsDeleted { get; init; }
}

/// <summary>Empty maps shared by elements without tags or attributes.</summary>
internal static class OsmElementEmpty
{
	public static readonly IReadOnlyDictionary<string, string> Tags = new Dictionary<string, string>(StringComparer.Ordinal);
	public static readonly IReadOnlyDictionary<string, string> Attributes = new Dictionary<string, string>(StringComparer.Ordinal);
}

/// <summary>A typed relation member reference in document order.</summary>
public sealed record OsmRelationMember(OsmElementType Type, long Ref, string Role)
{
	/// <summary>OSM XML member type spelling: "node", "way" or "relation".</summary>
	public string TypeName => Type switch
	{
		OsmElementType.Node => "node",
		OsmElementType.Way => "way",
		OsmElementType.Relation => "relation",
		_ => Type.ToString().ToLowerInvariant()
	};
}

public sealed record OsmNode(long Id, double Lat, double Lon)
{
	/// <summary>Ground elevation from ele=, in metres above sea level.</summary>
	public double? ElevationMeters { get; init; }

	/// <summary>All tags on the node (k/v pairs), including tags not interpreted by the converter.</summary>
	public IReadOnlyDictionary<string, string> Tags { get; init; } = OsmElementEmpty.Tags;

	/// <summary>Element provenance attributes (version, timestamp, changeset, user, uid, visible).</summary>
	public OsmElementMetadata Metadata { get; init; } = OsmElementMetadata.Empty;

	/// <summary>Every XML attribute present on the &lt;node&gt; element.</summary>
	public IReadOnlyDictionary<string, string> Attributes { get; init; } = OsmElementEmpty.Attributes;
}

/// <summary>A complete OSM way: ordered node references, all tags and element metadata.</summary>
public sealed class OsmWay
{
	public OsmWay(long id, long[] nodeIds, IReadOnlyDictionary<string, string>? tags = null)
	{
		Id = id;
		NodeIds = nodeIds;
		Tags = tags ?? OsmElementEmpty.Tags;
	}

	public long Id { get; }
	public long[] NodeIds { get; }
	public IReadOnlyDictionary<string, string> Tags { get; }
	public OsmElementMetadata Metadata { get; init; } = OsmElementMetadata.Empty;
	public IReadOnlyDictionary<string, string> Attributes { get; init; } = OsmElementEmpty.Attributes;

	/// <summary>True when the way starts and ends at the same node.</summary>
	public bool IsClosed => NodeIds.Length >= 2 && NodeIds[0] == NodeIds[^1];
}

/// <summary>A complete OSM relation: all tags, typed members (node, way, relation) and metadata.</summary>
public sealed class OsmRelation
{
	public OsmRelation(long id, IReadOnlyDictionary<string, string>? tags = null, IReadOnlyList<OsmRelationMember>? members = null)
	{
		Id = id;
		Tags = tags ?? OsmElementEmpty.Tags;
		Members = members ?? Array.Empty<OsmRelationMember>();
	}

	public long Id { get; }

	/// <summary>Value of the type=* tag, if present.</summary>
	public string? Type => Tags.TryGetValue("type", out string? value) ? value : null;

	public IReadOnlyDictionary<string, string> Tags { get; }
	public IReadOnlyList<OsmRelationMember> Members { get; }
	public OsmElementMetadata Metadata { get; init; } = OsmElementMetadata.Empty;
	public IReadOnlyDictionary<string, string> Attributes { get; init; } = OsmElementEmpty.Attributes;
}

public readonly record struct GeoBounds(double MinLat, double MaxLat, double MinLon, double MaxLon)
{
	public double CenterLat => (MinLat + MaxLat) * 0.5;
	public double CenterLon => (MinLon + MaxLon) * 0.5;
	public double HeightDegrees => MaxLat - MinLat;
	public double WidthDegrees => MaxLon - MinLon;

	public bool IsValid =>
		double.IsFinite(MinLat) && double.IsFinite(MaxLat) && double.IsFinite(MinLon) && double.IsFinite(MaxLon)
		&& MinLat >= -90 && MaxLat <= 90 && MinLon >= -180 && MaxLon <= 180
		&& MinLat < MaxLat && MinLon < MaxLon;

	/// <summary>True when the coordinate lies inside or on the boundary of this box.</summary>
	public bool Contains(double lat, double lon) =>
		lat >= MinLat && lat <= MaxLat && lon >= MinLon && lon <= MaxLon;

	public bool Encloses(GeoBounds other) =>
		other.MinLat >= MinLat && other.MaxLat <= MaxLat && other.MinLon >= MinLon && other.MaxLon <= MaxLon;
}

/// <summary>A building footprint in WGS84 coordinates with sanitised heights in metres.</summary>
public sealed class OsmBuilding
{
	public OsmBuilding(long id, long[] nodeIds, double height, double minHeight, double levels, bool isPart)
	{
		Id = id;
		NodeIds = nodeIds;
		Height = height;
		MinHeight = minHeight;
		Levels = levels;
		IsPart = isPart;
	}

	public long Id { get; }

	/// <summary>Open ring of node ids (the closing node is not repeated).</summary>
	public long[] NodeIds { get; }

	/// <summary>
	/// Inner rings of a multipolygon building (courtyards, light wells), each an open ring of
	/// node ids. Empty for a plain way building.
	/// </summary>
	public IReadOnlyList<long[]> InnerNodeIds { get; init; } = Array.Empty<long[]>();

	public double Height { get; }
	public double MinHeight { get; }
	public double Levels { get; }
	public bool IsPart { get; }

	/// <summary>Value of the building=* tag (e.g. "apartments"), when present.</summary>
	public string? BuildingKind { get; init; }

	/// <summary>Value of the name=* tag, when present.</summary>
	public string? Name { get; init; }

	/// <summary>Value of the addr:street=* tag, when present.</summary>
	public string? AddressStreet { get; init; }

	/// <summary>Value of the addr:housenumber=* tag, when present.</summary>
	public string? HouseNumber { get; init; }

	/// <summary>Roof form from roof:shape= (flat, gabled, pyramidal, ...).</summary>
	public string? RoofShape { get; init; }

	/// <summary>Roof height in metres from roof:height=.</summary>
	public double? RoofHeight { get; init; }

	/// <summary>Roof slope in degrees from roof:angle=; used when roof:height is absent.</summary>
	public double? RoofAngleDegrees { get; init; }

	/// <summary>Compass degrees the roof ridge descends toward, roof:direction=.</summary>
	public double? RoofDirectionDegrees { get; init; }

	/// <summary>Ridge alignment from roof:orientation= ("along" or "across").</summary>
	public string? RoofOrientation { get; init; }

	/// <summary>Lowest building level from building:min_level=; a floor offset above ground.</summary>
	public double? MinLevel { get; init; }

	/// <summary>True when the OSM <c>height</c> tag supplied a plausible height.</summary>
	public bool HasExplicitHeight { get; init; }

	/// <summary>True when the OSM <c>building:levels</c> tag supplied a plausible level count.</summary>
	public bool HasExplicitLevels { get; init; }

	/// <summary>
	/// Provenance for a height that was not supplied by OSM tags (for example
	/// <c>"overture_maps"</c>). Null for heights resolved purely from OSM data.
	/// </summary>
	public string? HeightSource { get; init; }
}

/// <summary>A road or highway centreline in WGS84 coordinates.</summary>
public sealed class OsmRoad
{
	public OsmRoad(
		long id,
		long[] nodeIds,
		string highwayType,
		string? name,
		int? layer,
		bool isBridge,
		bool isTunnel,
		double? width,
		string? surface,
		bool oneway,
		int? lanes)
	{
		Id = id;
		NodeIds = nodeIds;
		HighwayType = highwayType;
		Name = name;
		Layer = layer;
		IsBridge = isBridge;
		IsTunnel = isTunnel;
		Width = width;
		Surface = surface;
		Oneway = oneway;
		Lanes = lanes;
	}

	public long Id { get; }

	/// <summary>Ordered node ids forming the centreline (not closed).</summary>
	public long[] NodeIds { get; }

	/// <summary>Value of the highway=* tag (e.g., "residential", "motorway", "footway").</summary>
	public string HighwayType { get; }

	/// <summary>Value of the name=* tag if present.</summary>
	public string? Name { get; }

	/// <summary>Value of the layer=* tag if present.</summary>
	public int? Layer { get; }

	public bool IsBridge { get; }
	public bool IsTunnel { get; }

	/// <summary>Explicit width=* tag in metres if present.</summary>
	public double? Width { get; }

	/// <summary>Value of the surface=* tag if present.</summary>
	public string? Surface { get; }

	public bool Oneway { get; }

	/// <summary>Value of the lanes=* tag if present.</summary>
	public int? Lanes { get; }

	/// <summary>Raw tunnel=* value (e.g. "building_passage"), when present.</summary>
	public string? TunnelValue { get; init; }

	/// <summary>True for embankment=yes, false for cutting=yes, null when neither tag applies.</summary>
	public bool? IsEmbankment { get; init; }

	/// <summary>Height of an embankment or cutting in metres, from height=* or a default.</summary>
	public double? FeatureHeight { get; init; }

	/// <summary>Absolute elevation from ele=* in metres, when present on the road way.</summary>
	public double? ElevationMeters { get; init; }

	/// <summary>Raw sidewalk=* value ("both", "left", "right", "no", "separate", ...), when present.</summary>
	public string? Sidewalk { get; init; }

	/// <summary>Raw sidewalk:left=* value, overriding <see cref="Sidewalk"/> on the left side.</summary>
	public string? SidewalkLeft { get; init; }

	/// <summary>Raw sidewalk:right=* value, overriding <see cref="Sidewalk"/> on the right side.</summary>
	public string? SidewalkRight { get; init; }

	/// <summary>Raw cycleway=* value ("lane", "track", "opposite", "no", ...), when present.</summary>
	public string? Cycleway { get; init; }
	public string? CyclewayLeft { get; init; }
	public string? CyclewayRight { get; init; }

	/// <summary>True when a cycleway runs beside the given side of the road.</summary>
	public bool HasCyclewayLeft => ResolveCycleway(CyclewayLeft, left: true);
	public bool HasCyclewayRight => ResolveCycleway(CyclewayRight, left: false);

	/// <summary>Raw kerb=* value ("raised", "lowered", "flush", "no", ...), when present.</summary>
	public string? Kerb { get; init; }

	/// <summary>Raw crossing:markings=* value, when present.</summary>
	public string? CrossingMarkings { get; init; }

	/// <summary>True when a crossing has a refuge island (crossing:island=yes).</summary>
	public bool CrossingIsland { get; init; }

	/// <summary>True when the carriageway has painted lane markings.</summary>
	public bool LaneMarkings { get; init; }

	/// <summary>Raw area:highway=* value, when present.</summary>
	public string? AreaHighway { get; init; }

	/// <summary>Raw turn:lanes=* value, when present.</summary>
	public string? TurnLanes { get; init; }

	/// <summary>Lane count per direction from lanes:forward=* / lanes:backward=*.</summary>
	public int? LanesForward { get; init; }
	public int? LanesBackward { get; init; }

	private bool ResolveCycleway(string? specific, bool left)
	{
		string? value = !string.IsNullOrWhiteSpace(specific) ? specific : Cycleway;
		if (string.IsNullOrWhiteSpace(value))
			return false;
		return value.Trim().ToLowerInvariant() switch
		{
			"no" or "none" or "separate" => false,
			"left" => left,
			"right" => !left,
			_ => true
		};
	}

	/// <summary>Whether a raised sidewalk should run along the left (CCW) side of the centreline.</summary>
	public bool HasSidewalkLeft => ResolveSidewalk(SidewalkLeft, left: true);

	/// <summary>Whether a raised sidewalk should run along the right side of the centreline.</summary>
	public bool HasSidewalkRight => ResolveSidewalk(SidewalkRight, left: false);

	private bool ResolveSidewalk(string? specific, bool left)
	{
		string? value = !string.IsNullOrWhiteSpace(specific) ? specific : Sidewalk;
		if (string.IsNullOrWhiteSpace(value))
			return RealisticDimensions.DefaultSidewalk(HighwayType);

		return value.Trim().ToLowerInvariant() switch
		{
			"no" or "none" or "separate" => false,
			"both" or "yes" => true,
			"left" => left,
			"right" => !left,
			_ => RealisticDimensions.DefaultSidewalk(HighwayType)
		};
	}
}

/// <summary>Vegetation feature (tree point or forest/grass polygon) in WGS84 coordinates.</summary>
public sealed class OsmVegetation
{
	public OsmVegetation(
		long id,
		long[] nodeIds,
		VegetationType type,
		string? species,
		double? height,
		string sourceTag)
	{
		Id = id;
		NodeIds = nodeIds;
		Type = type;
		Species = species;
		Height = height;
		SourceTag = sourceTag;
	}

	public long Id { get; }

	/// <summary>Node ids: single element for point features (natural=tree), ring for polygons (landuse=forest).</summary>
	public long[] NodeIds { get; }

	public VegetationType Type { get; }

	/// <summary>Value of the species=* tag if present.</summary>
	public string? Species { get; }

	/// <summary>Height in metres for trees if present.</summary>
	public double? Height { get; }

	/// <summary>Original OSM tag that created this feature (e.g., "natural=tree", "landuse=forest").</summary>
	public string SourceTag { get; }

	/// <summary>Inner rings (holes) for a multipolygon vegetation area, as open node-id rings.</summary>
	public IReadOnlyList<long[]> InnerNodeIds { get; init; } = Array.Empty<long[]>();
}

public enum VegetationType
{
	Tree,
	Forest,
	Wood,
	Grass,
	Meadow,
	Scrub,
	Heath
}

/// <summary>
/// Import layers understood by the converter. Buildings are always imported and are
/// intentionally not a switchable layer. The order matches the layer list shown in the
/// GUI and documentation.
/// </summary>
public enum OsmLayer
{
	Roads,
	WaterBodies,
	Landuse,
	Trees,
	Vegetation,
	Amenities,
	PowerLines,
	Boundaries,
	Addresses,
	IndoorMapping,
	Relations,
	Nodes,
	Grass
}

/// <summary>Display and machine names for <see cref="OsmLayer"/> values, plus tolerant name parsing.</summary>
public static class OsmLayers
{
	public static IReadOnlyList<OsmLayer> AllInOrder { get; } = Enum.GetValues<OsmLayer>();

	/// <summary>Human-friendly layer name shown in the GUI.</summary>
	public static string DisplayName(OsmLayer layer) => layer switch
	{
		OsmLayer.Roads => "Roads & Railways",
		OsmLayer.WaterBodies => "Water Bodies",
		OsmLayer.Landuse => "Land Use",
		OsmLayer.Trees => "Trees",
		OsmLayer.Vegetation => "Woodland & Scrub",
		OsmLayer.Amenities => "Amenities & Transit",
		OsmLayer.PowerLines => "Power Lines",
		OsmLayer.Boundaries => "Boundaries & Barriers",
		OsmLayer.Addresses => "Addresses",
		OsmLayer.IndoorMapping => "Indoor Mapping",
		OsmLayer.Relations => "Routes & Restrictions",
		OsmLayer.Nodes => "Road Signs & Crossings",
		OsmLayer.Grass => "Grass & Meadows",
		_ => layer.ToString()
	};

	/// <summary>Short description of what a layer imports, shown under its name in the GUI.</summary>
	public static string Description(OsmLayer layer) => layer switch
	{
		OsmLayer.Roads => "Streets, paths, tram and rail tracks.",
		OsmLayer.WaterBodies => "Lakes, ponds, rivers and streams.",
		OsmLayer.Landuse => "Residential, commercial and industrial ground.",
		OsmLayer.Trees => "Single trees and trees scattered through woods.",
		OsmLayer.Vegetation => "Woods, scrub and natural ground cover.",
		OsmLayer.Amenities => "Services, attractions and transit stops.",
		OsmLayer.PowerLines => "Overhead lines, trolley wires and poles.",
		OsmLayer.Boundaries => "Administrative lines, walls, fences and gates.",
		OsmLayer.Addresses => "Street numbers and names on buildings.",
		OsmLayer.IndoorMapping => "Indoor areas, passages and entrances.",
		OsmLayer.Relations => "Bus and tram routes and turn restrictions.",
		OsmLayer.Nodes => "Traffic signs, crossings and railway switches.",
		OsmLayer.Grass => "Grass-textured ground patches.",
		_ => string.Empty
	};

	/// <summary>Stable CLI layer name; also accepted by <see cref="TryParse"/> along with the display name.</summary>
	public static string MachineName(OsmLayer layer) => layer switch
	{
		OsmLayer.Roads => "roads",
		OsmLayer.WaterBodies => "water-bodies",
		OsmLayer.Landuse => "landuse",
		OsmLayer.Trees => "trees",
		OsmLayer.Vegetation => "vegetation",
		OsmLayer.Amenities => "amenities",
		OsmLayer.PowerLines => "power-lines",
		OsmLayer.Boundaries => "boundaries",
		OsmLayer.Addresses => "addresses",
		OsmLayer.IndoorMapping => "indoor-mapping",
		OsmLayer.Relations => "relations",
		OsmLayer.Nodes => "nodes",
		OsmLayer.Grass => "grass",
		_ => layer.ToString()
	};

	private static string NormalizeName(string text) => text.Trim().ToLowerInvariant().Replace(" ", string.Empty).Replace("_", string.Empty).Replace("-", string.Empty);

	/// <summary>Parses a machine name or display name ignoring case, spaces, underscores and hyphens (e.g. "water bodies", "water_bodies").</summary>
	public static bool TryParse(string? text, out OsmLayer layer)
	{
		layer = default;
		if (string.IsNullOrWhiteSpace(text))
			return false;

		string normalized = NormalizeName(text);
		foreach (OsmLayer candidate in AllInOrder)
		{
			if (normalized == NormalizeName(MachineName(candidate)) || normalized == NormalizeName(DisplayName(candidate)))
			{
				layer = candidate;
				return true;
			}
		}

		// Short aliases accepted on the command line.
		(layer, bool ok) = normalized switch
		{
			"road" or "highway" or "highways" => (OsmLayer.Roads, true),
			"water" or "waterbody" or "waterbodies" => (OsmLayer.WaterBodies, true),
			"tree" => (OsmLayer.Trees, true),
			"amenity" or "amenities" => (OsmLayer.Amenities, true),
			"powerline" or "powerlines" or "electricity" => (OsmLayer.PowerLines, true),
			"boundary" or "boundaries" or "barriers" => (OsmLayer.Boundaries, true),
			"address" or "addresses" => (OsmLayer.Addresses, true),
			"indoor" => (OsmLayer.IndoorMapping, true),
			"relation" => (OsmLayer.Relations, true),
			"node" => (OsmLayer.Nodes, true),
			_ => (default, false)
		};
		return ok;
	}

	/// <summary>
	/// Parses a layer selection such as "all", "none", "roads,water bodies,trees",
	/// "+roads,-nodes" or "-grass". Bare and '+'-prefixed names enable a layer,
	/// '-'-prefixed names disable it; when the first token disables, the selection
	/// starts from <see cref="OsmLayerSet.All"/>, otherwise from <see cref="OsmLayerSet.None"/>.
	/// Separators are commas, semicolons and '+' between tokens.
	/// </summary>
	public static bool TryParseSet(string? text, out OsmLayerSet set)
	{
		set = OsmLayerSet.None;
		if (string.IsNullOrWhiteSpace(text))
			return false;

		string trimmed = text.Trim();
		if (string.Equals(trimmed, "all", StringComparison.OrdinalIgnoreCase))
		{
			set = OsmLayerSet.All;
			return true;
		}
		if (string.Equals(trimmed, "none", StringComparison.OrdinalIgnoreCase) || trimmed == "0")
		{
			set = OsmLayerSet.None;
			return true;
		}

		string[] tokens = trimmed.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		if (tokens.Length == 0)
			return false;

		bool startsWithDisable = tokens[0].TrimStart().StartsWith('-');
		OsmLayerSet current = startsWithDisable ? OsmLayerSet.All : OsmLayerSet.None;
		foreach (string rawToken in tokens)
		{
			// A token may itself carry '+' enable prefixes for following names ("+roads+trees").
			string[] subTokens = rawToken.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			foreach (string subToken in subTokens)
			{
				string token = subToken.Trim();
				bool disable = token.StartsWith('-');
				if (disable)
					token = token[1..].Trim();
				if (!TryParse(token, out OsmLayer layer))
					return false;
				current = current.With(layer, !disable);
			}
		}

		set = current;
		return true;
	}
}

/// <summary>Bit mask of enabled <see cref="OsmLayer"/> values. <see cref="All"/> enables every layer.</summary>
public readonly record struct OsmLayerSet(int Mask)
{
	public const int AllMask = (1 << 13) - 1;

	public OsmLayerSet()
		: this(AllMask)
	{
	}

	public static OsmLayerSet All => new(AllMask);
	public static OsmLayerSet None => new(0);

	public bool Contains(OsmLayer layer) => (Mask & (1 << (int)layer)) != 0;

	public OsmLayerSet With(OsmLayer layer, bool enabled) =>
		enabled ? new OsmLayerSet(Mask | (1 << (int)layer)) : new OsmLayerSet(Mask & ~(1 << (int)layer));
}

/// <summary>Classified point features exported as small props (signs, stops, gates, crossings).</summary>
public enum OsmPointKind
{
	TrafficSignals,
	Crossing,
	GiveWay,
	StopSign,
	BusStop,
	TramStop,
	RailwayCrossing,
	RailwaySwitch,
	Gate,
	Pole,
	Entrance,
	AmenityMarker,
	RestrictionSign,
	Bench,
	Cafe,
	Memorial,
	Artwork,
	ShopSign,
	Toilets,
	WasteBin,
	ParkSign,
	StopPosition,
	Bollard,
	Block,
	Kerb,

	// Arnis "Everything else" families (amenities, street furniture, man_made, power,
	// historic, emergency, advertising, tourism, doors).
	DrinkingWater,
	VendingMachine,
	Atm,
	RecyclingContainer,
	BicycleParking,
	Shelter,
	Fountain,
	PicnicTable,
	Mast,
	Chimney,
	WaterTower,
	Silo,
	StorageTank,
	WaterWell,
	Lighthouse,
	Crane,
	SummitCross,
	PowerTower,
	WindTurbine,
	SolarPanel,
	WaysideCross,
	WaysideShrine,
	Pyramid,
	FireHydrant,
	Billboard,
	AdvertisingColumn,
	Flagpole,
	PosterBox,
	InformationBoard,
	StreetLamp
}

/// <summary>A tagged OSM node classified for prop export.</summary>
public sealed class OsmPointFeature
{
	public OsmPointFeature(long id, long nodeId, OsmPointKind kind, OsmLayer layer, string? name, string? direction)
	{
		Id = id;
		NodeId = nodeId;
		Kind = kind;
		Layer = layer;
		Name = name;
		Direction = direction;
	}

	public long Id { get; }
	public long NodeId { get; }
	public OsmPointKind Kind { get; }
	public OsmLayer Layer { get; }
	public string? Name { get; }
	public string? Direction { get; }
	/// <summary>Raw OSM kerb=* value on a crossing node (flush, lowered, raised).</summary>
	public string? Kerb { get; init; }
	/// <summary>Raw OSM crossing:markings=* value on a crossing node.</summary>
	public string? CrossingMarkings { get; init; }
	/// <summary>True when a crossing has a refuge island (crossing:island=yes).</summary>
	public bool CrossingIsland { get; init; }
	/// <summary>Subtype tag captured by the matching processor: memorial/statue/obelisk, information=board/map, tower:type, shelter_type, etc.</summary>
	public string? Variant { get; init; }
	/// <summary>Parsed OSM height tag in metres when physically plausible; renderers fall back to realistic defaults.</summary>
	public double? HeightMeters { get; init; }
}

/// <summary>A water polygon (natural=water, waterway=*bank) or linear waterway (river, stream, canal).</summary>
public sealed class OsmWaterBody
{
	public OsmWaterBody(long id, long[] nodeIds, string waterType, string? name, bool isLinear, double widthMeters)
	{
		Id = id;
		NodeIds = nodeIds;
		WaterType = waterType;
		Name = name;
		IsLinear = isLinear;
		WidthMeters = widthMeters;
	}

	public long Id { get; }
	public long[] NodeIds { get; }
	public string WaterType { get; }
	public string? Name { get; }
	public bool IsLinear { get; }
	/// <summary>Surface width for linear waterways; ignored for polygons.</summary>
	public double WidthMeters { get; }

	/// <summary>Inner rings (islands) for a multipolygon water body, as open node-id rings.</summary>
	public IReadOnlyList<long[]> InnerNodeIds { get; init; } = Array.Empty<long[]>();
}
/// <summary>A landuse or leisure polygon rendered as a ground patch.</summary>
public sealed class OsmLandusePolygon
{
	public OsmLandusePolygon(long id, long[] nodeIds, string landuse, string? name)
	{
		Id = id;
		NodeIds = nodeIds;
		Landuse = landuse;
		Name = name;
	}

	public long Id { get; }
	public long[] NodeIds { get; }
	public string Landuse { get; }
	public string? Name { get; }

	/// <summary>Inner rings (holes) for a multipolygon area, as open node-id rings.</summary>
	public IReadOnlyList<long[]> InnerNodeIds { get; init; } = Array.Empty<long[]>();

	/// <summary>Leisure and grass-like landuse values exported with the grass material.</summary>
	public bool IsGrassSurface => Landuse.ToLowerInvariant() is
		"park" or "garden" or "playground" or "pitch" or "grass" or "meadow"
		or "nature_reserve" or "recreation_ground" or "sports_centre" or "stadium";

	/// <summary>Paved landuse values exported with the road material.</summary>
	public bool IsPavedSurface => string.Equals(Landuse, "parking", StringComparison.OrdinalIgnoreCase);
}

/// <summary>A railway/tram centreline rendered as a track bed with two steel rails.</summary>
public sealed class OsmRailway
{
	public OsmRailway(long id, long[] nodeIds, string railwayType, string? name, double? gaugeMeters, bool electrified)
	{
		Id = id;
		NodeIds = nodeIds;
		RailwayType = railwayType;
		Name = name;
		GaugeMeters = gaugeMeters;
		Electrified = electrified;
	}

	public long Id { get; }
	public long[] NodeIds { get; }
	public string RailwayType { get; }
	public string? Name { get; }
	public double? GaugeMeters { get; }
	public bool Electrified { get; }
}

/// <summary>A linear barrier (wall, fence, hedge) rendered as a low solid wall.</summary>
public sealed class OsmBarrier
{
	public OsmBarrier(long id, long[] nodeIds, string barrierType, double? heightMeters)
	{
		Id = id;
		NodeIds = nodeIds;
		BarrierType = barrierType;
		HeightMeters = heightMeters;
	}

	public long Id { get; }
	public long[] NodeIds { get; }
	public string BarrierType { get; }
	public double? HeightMeters { get; }
}

/// <summary>An overhead power line rendered as a suspended ribbon.</summary>
public sealed class OsmPowerLine
{
	public OsmPowerLine(long id, long[] nodeIds, string powerType, double? voltage, double heightMeters)
	{
		Id = id;
		NodeIds = nodeIds;
		PowerType = powerType;
		Voltage = voltage;
		HeightMeters = heightMeters;
	}

	public long Id { get; }
	public long[] NodeIds { get; }
	public string PowerType { get; }
	public double? Voltage { get; }
	/// <summary>Suspension height above ground in metres (trolley wire ≈ 5.5 m, distribution line ≈ 8 m).</summary>
	public double HeightMeters { get; }
}

/// <summary>A boundary way rendered as a low marker wall.</summary>
public sealed class OsmBoundary
{
	public OsmBoundary(long id, long[] nodeIds, string boundaryType, string? name, int? adminLevel)
	{
		Id = id;
		NodeIds = nodeIds;
		BoundaryType = boundaryType;
		Name = name;
		AdminLevel = adminLevel;
	}

	public long Id { get; }
	public long[] NodeIds { get; }
	public string BoundaryType { get; }
	public string? Name { get; }
	public int? AdminLevel { get; }
}

/// <summary>A public-transport route relation rendered as a coloured ribbon over its member ways.</summary>
public sealed class OsmRoute
{
	public OsmRoute(long id, string? routeRef, string? name, string routeType, long[] memberWayIds)
	{
		Id = id;
		Ref = routeRef;
		Name = name;
		RouteType = routeType;
		MemberWayIds = memberWayIds;
	}

	public long Id { get; }
	public string? Ref { get; }
	public string? Name { get; }
	public string RouteType { get; }
	public long[] MemberWayIds { get; }
}

/// <summary>A turn-restriction relation rendered as a sign marker at the via node.</summary>
public sealed class OsmRestriction
{
	public OsmRestriction(long id, long viaNodeId, string restriction)
	{
		Id = id;
		ViaNodeId = viaNodeId;
		Restriction = restriction;
	}

	public long Id { get; }
	public long ViaNodeId { get; }
	public string Restriction { get; }
}

/// <summary>An indoor passage (tunnel=building_passage) rendered as a floored corridor with side walls.</summary>
public sealed class OsmIndoorPassage
{
	public OsmIndoorPassage(long id, long[] nodeIds, double? widthMeters)
	{
		Id = id;
		NodeIds = nodeIds;
		WidthMeters = widthMeters;
	}

	public long Id { get; }
	public long[] NodeIds { get; }
	public double? WidthMeters { get; }
}

/// <summary>An indoor area polygon (indoor=*) rendered as a floor patch at its level height.</summary>
public sealed class OsmIndoorArea
{
	public OsmIndoorArea(long id, long[] nodeIds, string indoorType, double levelMeters)
	{
		Id = id;
		NodeIds = nodeIds;
		IndoorType = indoorType;
		LevelMeters = levelMeters;
	}

	public long Id { get; }
	public long[] NodeIds { get; }
	public string IndoorType { get; }
	/// <summary>Floor height in metres derived from level=* (3 m per level).</summary>
	public double LevelMeters { get; }
}

public sealed class OsmMap
{
	public OsmMap(
		string version,
		GeoBounds bounds,
		bool boundsDerivedFromNodes,
		IReadOnlyDictionary<long, OsmNode> nodes,
		IReadOnlyList<OsmBuilding> buildings,
		IReadOnlyList<OsmRoad> roads,
		IReadOnlyList<OsmVegetation> vegetation,
		IReadOnlyList<string> warnings,
		int skippedBuildings,
		int skippedRoads,
		int skippedVegetation,
		IReadOnlyList<OsmWaterBody>? waterBodies = null,
		IReadOnlyList<OsmLandusePolygon>? landusePolygons = null,
		IReadOnlyList<OsmRailway>? railways = null,
		IReadOnlyList<OsmBarrier>? barriers = null,
		IReadOnlyList<OsmPointFeature>? pointFeatures = null,
		IReadOnlyList<OsmPowerLine>? powerLines = null,
		IReadOnlyList<OsmBoundary>? boundaries = null,
		IReadOnlyList<OsmRoute>? routes = null,
		IReadOnlyList<OsmRestriction>? restrictions = null,
		IReadOnlyList<OsmIndoorPassage>? indoorPassages = null,
		IReadOnlyList<OsmIndoorArea>? indoorAreas = null,
		IReadOnlyList<string>? relationWarnings = null,
		IReadOnlyList<OsmWay>? ways = null,
		IReadOnlyList<OsmRelation>? relations = null,
		IReadOnlyDictionary<string, string>? attributes = null)
	{
		Version = version;
		Bounds = bounds;
		BoundsDerivedFromNodes = boundsDerivedFromNodes;
		Nodes = nodes;
		Buildings = buildings;
		Roads = roads;
		Vegetation = vegetation;
		Warnings = warnings;
		SkippedBuildings = skippedBuildings;
		SkippedRoads = skippedRoads;
		SkippedVegetation = skippedVegetation;
		WaterBodies = waterBodies ?? Array.Empty<OsmWaterBody>();
		LandusePolygons = landusePolygons ?? Array.Empty<OsmLandusePolygon>();
		Railways = railways ?? Array.Empty<OsmRailway>();
		Barriers = barriers ?? Array.Empty<OsmBarrier>();
		PointFeatures = pointFeatures ?? Array.Empty<OsmPointFeature>();
		PowerLines = powerLines ?? Array.Empty<OsmPowerLine>();
		Boundaries = boundaries ?? Array.Empty<OsmBoundary>();
		Routes = routes ?? Array.Empty<OsmRoute>();
		Restrictions = restrictions ?? Array.Empty<OsmRestriction>();
		IndoorPassages = indoorPassages ?? Array.Empty<OsmIndoorPassage>();
		IndoorAreas = indoorAreas ?? Array.Empty<OsmIndoorArea>();
		RelationWarnings = relationWarnings ?? Array.Empty<string>();
		Ways = ways ?? Array.Empty<OsmWay>();
		Relations = relations ?? Array.Empty<OsmRelation>();
		Attributes = attributes ?? OsmElementEmpty.Attributes;
	}

	public string Version { get; }
	public GeoBounds Bounds { get; }
	public bool BoundsDerivedFromNodes { get; }
	public IReadOnlyDictionary<long, OsmNode> Nodes { get; }
	public IReadOnlyList<OsmBuilding> Buildings { get; }
	public IReadOnlyList<OsmRoad> Roads { get; }
	public IReadOnlyList<OsmVegetation> Vegetation { get; }
	public IReadOnlyList<string> Warnings { get; }
	public int SkippedBuildings { get; }
	public int SkippedRoads { get; }
	public int SkippedVegetation { get; }
	public IReadOnlyList<OsmWaterBody> WaterBodies { get; }
	public IReadOnlyList<OsmLandusePolygon> LandusePolygons { get; }
	public IReadOnlyList<OsmRailway> Railways { get; }
	public IReadOnlyList<OsmBarrier> Barriers { get; }
	public IReadOnlyList<OsmPointFeature> PointFeatures { get; }
	public IReadOnlyList<OsmPowerLine> PowerLines { get; }
	public IReadOnlyList<OsmBoundary> Boundaries { get; }
	public IReadOnlyList<OsmRoute> Routes { get; }
	public IReadOnlyList<OsmRestriction> Restrictions { get; }
	public IReadOnlyList<OsmIndoorPassage> IndoorPassages { get; }
	public IReadOnlyList<OsmIndoorArea> IndoorAreas { get; }

	/// <summary>Relations that were recognised but not fully rendered (e.g. multipolygon holes, boundary relations).</summary>
	public IReadOnlyList<string> RelationWarnings { get; }

	/// <summary>Every way in input order with its complete tags, node references and metadata.</summary>
	public IReadOnlyList<OsmWay> Ways { get; }

	/// <summary>Every relation in input order with its complete tags, typed members and metadata.</summary>
	public IReadOnlyList<OsmRelation> Relations { get; }

	/// <summary>All attributes present on the root &lt;osm&gt;/&lt;osmChange&gt; element (version, generator, ...).</summary>
	public IReadOnlyDictionary<string, string> Attributes { get; }
}

/// <summary>Raised when the input is not valid OSM XML or has no usable coordinates.</summary>
public sealed class OsmFormatException : Exception
{
	public OsmFormatException(string message) : base(message) { }
	public OsmFormatException(string message, Exception innerException) : base(message, innerException) { }
}
