namespace Osm2ValveMaps.Core;

/// <summary>
/// One element processor, mirroring Arnis's <c>src/element_processing/</c> modules: it inspects
/// the tags of a node and claims the feature when it belongs to its tag family. The pipeline
/// runs processors in a fixed order and stops at the first match.
/// </summary>
internal interface IOsmPointProcessor
{
	/// <summary>Arnis processor module name this class mirrors (used by tests and docs).</summary>
	string Name { get; }

	bool TryProcess(OsmPointProcessingContext context);
}

/// <summary>Mutable result holder passed through <see cref="OsmPointPipeline"/> processors.</summary>
internal sealed class OsmPointProcessingContext
{
	private readonly IReadOnlyDictionary<string, string> _tags;

	public OsmPointProcessingContext(IReadOnlyDictionary<string, string> tags)
	{
		_tags = tags;
		double? height = MeasurementParser.ParseLength(Get("height"));
		HeightMeters = height is > 0 and <= 1000 ? height : null;
	}

	public string Get(string key) => _tags.TryGetValue(key, out string? value) ? value : string.Empty;

	public bool Has(string key) => _tags.ContainsKey(key);

	public bool Is(string key, string value) => string.Equals(Get(key), value, StringComparison.OrdinalIgnoreCase);

	public OsmPointKind Kind { get; private set; }
	public OsmLayer Layer { get; private set; }
	public string? Variant { get; private set; }
	public double? HeightMeters { get; }

	public bool Match(OsmPointKind kind, OsmLayer layer, string? variant = null)
	{
		Kind = kind;
		Layer = layer;
		Variant = string.IsNullOrWhiteSpace(variant) ? null : variant.Trim().ToLowerInvariant();
		return true;
	}
}

internal readonly record struct OsmPointClassification(
	OsmPointKind Kind,
	OsmLayer Layer,
	string? Variant,
	double? HeightMeters);

/// <summary>
/// Ordered node classifier. Each processor owns one tag family, in the same grouping as the
/// Arnis "Element Processors" wiki: transit/barriers/power first (existing behaviour), then
/// the "Everything else" properties families, with the legacy generic shop/amenity fallback last.
/// </summary>
internal static class OsmPointPipeline
{
	private static readonly IOsmPointProcessor[] Processors =
	[
		new HighwaysPointProcessor(),
		new RailwaysPointProcessor(),
		new BarriersPointProcessor(),
		new PowerPointProcessor(),
		new DoorsPointProcessor(),
		new HistoricPointProcessor(),
		new TourismPointProcessor(),
		new LeisurePointProcessor(),
		new AmenitiesPointProcessor(),
		new StreetFurniturePointProcessor(),
		new ManMadePointProcessor(),
		new EmergencyPointProcessor(),
		new AdvertisingPointProcessor(),
		new FallbackPointProcessor(),
	];

	public static IReadOnlyList<IOsmPointProcessor> OrderedProcessors => Processors;

	public static bool TryClassify(
		IReadOnlyDictionary<string, string> tags,
		out OsmPointClassification classification)
	{
		var context = new OsmPointProcessingContext(tags);
		foreach (IOsmPointProcessor processor in Processors)
		{
			if (processor.TryProcess(context))
			{
				classification = new OsmPointClassification(
					context.Kind,
					context.Layer,
					context.Variant,
					context.HeightMeters);
				return true;
			}
		}

		classification = default;
		return false;
	}
}
