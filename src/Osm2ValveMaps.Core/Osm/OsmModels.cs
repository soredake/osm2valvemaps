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

public sealed class OsmMap
{
	public OsmMap(
		string version,
		GeoBounds bounds,
		bool boundsDerivedFromNodes,
		IReadOnlyDictionary<long, OsmNode> nodes,
		IReadOnlyList<OsmBuilding> buildings,
		IReadOnlyList<string> warnings,
		int skippedBuildings)
	{
		Version = version;
		Bounds = bounds;
		BoundsDerivedFromNodes = boundsDerivedFromNodes;
		Nodes = nodes;
		Buildings = buildings;
		Warnings = warnings;
		SkippedBuildings = skippedBuildings;
	}

	public string Version { get; }
	public GeoBounds Bounds { get; }
	public bool BoundsDerivedFromNodes { get; }
	public IReadOnlyDictionary<long, OsmNode> Nodes { get; }
	public IReadOnlyList<OsmBuilding> Buildings { get; }
	public IReadOnlyList<string> Warnings { get; }
	public int SkippedBuildings { get; }
}

/// <summary>Raised when the input is not valid OSM XML or has no usable coordinates.</summary>
public sealed class OsmFormatException : Exception
{
	public OsmFormatException(string message) : base(message) { }
	public OsmFormatException(string message, Exception innerException) : base(message, innerException) { }
}
