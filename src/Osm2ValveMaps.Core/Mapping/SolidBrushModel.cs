namespace Osm2ValveMaps.Core;

/// <summary>
/// Counts the solid collision brushes a region produces, so a tile budget can be expressed in
/// clipnodes rather than in face-plane definitions. Only features that become solid world
/// brushes inside worldspawn are counted: building parts, the six shell boxes, road segments and
/// the prism ribbons used by the newer import layers. Point entities and vegetation models do not
/// contribute collision hulls.
/// </summary>
/// <remarks>
/// The counts mirror <c>MapExporter</c>: each building part is one prism, each road centerline
/// segment is one box, and each ribbon segment is one prism. When a footprint is too concave the
/// exporter splits it into more parts, so every feature carries a small safety factor.
/// </remarks>
public static class SolidBrushModel
{
	/// <summary>Shared safety factor for exporter-side convex splitting of concave footprints.</summary>
	public const double SplitFactor = 1.15;

	/// <summary>Brushes produced by the six shell boxes (sky walls plus ground).</summary>
	public const int ShellBrushes = 6;

	/// <summary>Counts the solid brushes a layout will export.</summary>
	public static int Count(MapLayout layout)
	{
		ArgumentNullException.ThrowIfNull(layout);

		int brushes = ShellBrushes;

		foreach (PlacedBuilding building in layout.Buildings)
			brushes += Math.Max(1, (int)Math.Ceiling(building.Parts.Count * SplitFactor));

		foreach (PlacedRoad road in layout.Roads)
			brushes += Math.Max(1, road.Centerline.Length - 1);

		foreach (PlacedWaterBody water in layout.WaterBodies)
		{
			if (water.Footprint is not null)
				brushes += (int)Math.Ceiling(SplitFactor);
			if (water.Centerline is not null)
				brushes += Math.Max(1, water.Centerline.Length - 1);
		}

		foreach (PlacedLanduse _ in layout.Landuse)
			brushes += (int)Math.Ceiling(SplitFactor);

		foreach (PlacedRailway railway in layout.Railways)
			brushes += 3 * Math.Max(1, railway.Centerline.Length - 1);

		foreach (PlacedBarrier barrier in layout.Barriers)
			brushes += Math.Max(1, barrier.Centerline.Length - 1);

		foreach (PlacedPowerLine line in layout.PowerLines)
			brushes += Math.Max(1, line.Centerline.Length - 1);

		foreach (PlacedBoundary boundary in layout.Boundaries)
			brushes += Math.Max(1, boundary.Centerline.Length - 1);

		foreach (PlacedRoute route in layout.Routes)
			foreach (Vec3[] segment in route.Segments)
				brushes += Math.Max(1, segment.Length - 1);

		foreach (PlacedIndoorPassage passage in layout.IndoorPassages)
			brushes += 3 * Math.Max(1, passage.Centerline.Length - 1);

		foreach (PlacedIndoorArea _ in layout.IndoorAreas)
			brushes += (int)Math.Ceiling(SplitFactor);

		foreach (PlacedPoint _ in layout.Points)
			brushes++;

		foreach (PlacedRestriction _ in layout.Restrictions)
			brushes++;

		return brushes;
	}

	/// <summary>Per-building solid brushes, including the shared shell on the first building only.</summary>
	public static int ForBuilding(PlacedBuilding building, bool includeShell = false)
	{
		ArgumentNullException.ThrowIfNull(building);
		int parts = Math.Max(1, (int)Math.Ceiling(building.Parts.Count * SplitFactor));
		return includeShell ? parts + ShellBrushes : parts;
	}
}
