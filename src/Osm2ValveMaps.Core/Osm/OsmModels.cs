namespace Osm2ValveMaps.Core;

public sealed record OsmNode(long Id, double Lat, double Lon);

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

	public double Height { get; }
	public double MinHeight { get; }
	public double Levels { get; }
	public bool IsPart { get; }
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
		int skippedVegetation)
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
}

/// <summary>Raised when the input is not valid OSM XML or has no usable coordinates.</summary>
public sealed class OsmFormatException : Exception
{
	public OsmFormatException(string message) : base(message) { }
	public OsmFormatException(string message, Exception innerException) : base(message, innerException) { }
}
