namespace Osm2ValveMaps.Core;

/// <summary>Mirrors Arnis <c>power.rs</c>: poles, pylons, wind turbines and solar generators. Also keeps existing pole mapping.</summary>
internal sealed class PowerPointProcessor : IOsmPointProcessor
{
	public string Name => "power";

	public bool TryProcess(OsmPointProcessingContext context)
	{
		string power = context.Get("power").ToLowerInvariant();
		if (context.Is("man_made", "pole") || power == "pole")
			return context.Match(OsmPointKind.Pole, OsmLayer.PowerLines);

		if (power is "tower" or "pylon")
			return context.Match(OsmPointKind.PowerTower, OsmLayer.PowerLines, context.Get("tower:type"));

		if (power == "generator")
		{
			string source = context.Get("generator:source").ToLowerInvariant();
			if (source == "wind" || context.Is("generator:method", "wind-turbine"))
				return context.Match(OsmPointKind.WindTurbine, OsmLayer.PowerLines);
			if (source == "solar")
				return context.Match(OsmPointKind.SolarPanel, OsmLayer.PowerLines);
		}

		return false;
	}
}
