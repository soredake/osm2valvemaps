namespace Osm2ValveMaps.Core;

/// <summary>Mirrors Arnis <c>barriers.rs</c> node handling: bollards, blocks, kerbs and gates.</summary>
internal sealed class BarriersPointProcessor : IOsmPointProcessor
{
	public string Name => "barriers";

	public bool TryProcess(OsmPointProcessingContext context)
	{
		string barrier = context.Get("barrier");
		switch (barrier.ToLowerInvariant())
		{
			case "bollard":
				return context.Match(OsmPointKind.Bollard, OsmLayer.Boundaries);
			case "block":
				return context.Match(OsmPointKind.Block, OsmLayer.Boundaries);
			case "kerb":
				return context.Match(OsmPointKind.Kerb, OsmLayer.Boundaries, context.Get("kerb").ToLowerInvariant());
		}

		if (barrier.Contains("gate", StringComparison.OrdinalIgnoreCase))
			return context.Match(OsmPointKind.Gate, OsmLayer.Boundaries);

		return false;
	}
}
