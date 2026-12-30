using System.Globalization;

namespace Osm2ValveMaps.Core;

/// <summary>
/// Computes a rectangular sky/ground shell around the generated geometry while staying inside
/// the destination engine's world bounds. Coordinates are in exported Hammer units.
/// </summary>
public sealed class ShellGeometry
{
	public const double Thickness = 64.0;
	public const double Padding = 128.0;
	public const double EmptyHalfExtent = 512.0;
	public const double EmptyClearHeight = 512.0;

	private ShellGeometry(Vec3 outerMin, Vec3 outerMax, Vec3 innerMin, Vec3 innerMax, bool hasBuildings)
	{
		OuterMin = outerMin;
		OuterMax = outerMax;
		InnerMin = innerMin;
		InnerMax = innerMax;
		HasBuildings = hasBuildings;
	}

	public Vec3 OuterMin { get; }
	public Vec3 OuterMax { get; }
	/// <summary>Minimum corner of the clear interior volume (z = floor top = 0).</summary>
	public Vec3 InnerMin { get; }
	/// <summary>Maximum corner of the clear interior volume (z = underside of the sky ceiling).</summary>
	public Vec3 InnerMax { get; }
	public bool HasBuildings { get; }

	/// <summary>Player spawn position in X/Y; exporters set the engine-specific height.</summary>
	public Vec3 SpawnPlanPosition => new(
		(InnerMin.X + InnerMax.X) * 0.5,
		(InnerMin.Y + InnerMax.Y) * 0.5,
		0);

	/// <summary>A point above the tallest building, below the shell ceiling.</summary>
	public Vec3 LightOrigin => new(
		(InnerMin.X + InnerMax.X) * 0.5,
		(InnerMin.Y + InnerMax.Y) * 0.5,
		InnerMax.Z - Thickness);

	/// <summary>Six non-overlapping shell brushes: top, ground, left, right, north, south.</summary>
	public IReadOnlyList<(Vec3 Min, Vec3 Max)> Boxes
	{
		get
		{
			double top = InnerMax.Z;
			return new[]
			{
				(new Vec3(OuterMin.X, OuterMin.Y, top), new Vec3(OuterMax.X, OuterMax.Y, OuterMax.Z)), // sky ceiling
				(new Vec3(OuterMin.X, OuterMin.Y, OuterMin.Z), new Vec3(OuterMax.X, OuterMax.Y, 0)), // ground slab
				(new Vec3(OuterMin.X, OuterMin.Y, 0), new Vec3(InnerMin.X, OuterMax.Y, top)), // left (-X)
				(new Vec3(InnerMax.X, OuterMin.Y, 0), new Vec3(OuterMax.X, OuterMax.Y, top)), // right (+X)
				(new Vec3(InnerMin.X, InnerMax.Y, 0), new Vec3(InnerMax.X, OuterMax.Y, top)), // north (+Y)
				(new Vec3(InnerMin.X, OuterMin.Y, 0), new Vec3(InnerMax.X, InnerMin.Y, top)) // south (-Y)
			};
		}
	}

	public static ShellGeometry Compute(MapLayout layout, MapOptions options, TargetProfile profile, string formatLabel)
	{
		ArgumentNullException.ThrowIfNull(layout);
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(profile);

		double unitsPerMeter = options.UnitsPerMeter;

		if (layout.IsEmpty)
		{
			var innerMin = new Vec3(-EmptyHalfExtent, -EmptyHalfExtent, 0);
			var innerMax = new Vec3(EmptyHalfExtent, EmptyHalfExtent, EmptyClearHeight);
			var outerMin = new Vec3(innerMin.X - Thickness, innerMin.Y - Thickness, -Thickness);
			var outerMax = new Vec3(innerMax.X + Thickness, innerMax.Y + Thickness, innerMax.Z + Thickness);
			ValidateBounds(outerMin, outerMax, options, profile, formatLabel);
			return new ShellGeometry(outerMin, outerMax, innerMin, innerMax, false);
		}

		bool hasGeometry = false;
		double minX = 0, maxX = 0, minNorth = 0, maxNorth = 0, maxHeight = 0;

		void IncludePoint(double x, double north, double radius, double top)
		{
			double loX = x - radius;
			double hiX = x + radius;
			double loNorth = north - radius;
			double hiNorth = north + radius;
			if (!hasGeometry)
			{
				minX = loX;
				maxX = hiX;
				minNorth = loNorth;
				maxNorth = hiNorth;
				hasGeometry = true;
			}
			else
			{
				minX = Math.Min(minX, loX);
				maxX = Math.Max(maxX, hiX);
				minNorth = Math.Min(minNorth, loNorth);
				maxNorth = Math.Max(maxNorth, hiNorth);
			}
			if (top > maxHeight)
				maxHeight = top;
		}

		void IncludePolygon(Polygon polygon, double top)
		{
			foreach (Vec3 vertex in polygon.Vertices)
				IncludePoint(vertex.X, vertex.Z, 0, top);
		}

		void IncludeLine(Vec3[] line, double halfWidth, double top)
		{
			foreach (Vec3 vertex in line)
				IncludePoint(vertex.X, vertex.Z, halfWidth, top);
		}

		foreach (PlacedBuilding building in layout.Buildings)
			IncludePolygon(building.Footprint, building.Height);

		double roadTop = RealisticDimensions.SidewalkSurfaceHeightMeters;
		foreach (PlacedRoad road in layout.Roads)
		{
			double halfWidth = road.Width * 0.5;
			if (road.Source.HasSidewalkLeft || road.Source.HasSidewalkRight)
				halfWidth += RealisticDimensions.SidewalkWidthFor(road.Source.HighwayType);
			IncludeLine(road.Centerline, halfWidth, roadTop);
		}

		foreach (PlacedVegetation vegetation in layout.Vegetation)
		{
			if (vegetation.Footprint is not null)
			{
				IncludePolygon(vegetation.Footprint, 0.05);
				continue;
			}

			double treeHeight = RealisticDimensions.TreeHeightMeters(vegetation.Source.Height);
			double canopyRadius = RealisticDimensions.TreeCrownFor(treeHeight).BottomRadiusMeters;
			IncludePoint(vegetation.Position.X, vegetation.Position.Z, canopyRadius, treeHeight);
		}

		foreach (PlacedWaterBody water in layout.WaterBodies)
		{
			if (water.Footprint is not null)
				IncludePolygon(water.Footprint, 0.02);
			if (water.Centerline is not null)
				IncludeLine(water.Centerline, water.Width * 0.5, 0.02);
		}

		foreach (PlacedLanduse area in layout.Landuse)
			IncludePolygon(area.Footprint, 0.04);

		foreach (PlacedRailway railway in layout.Railways)
		{
			double halfWidth = Math.Max(
				railway.GaugeMeters * 0.5 + 0.06,
				RealisticDimensions.RailwayBallastWidthMeters(railway.GaugeMeters, railway.Source.RailwayType) * 0.5);
			IncludeLine(railway.Centerline, halfWidth, 0.16);
		}

		foreach (PlacedBarrier barrier in layout.Barriers)
			IncludeLine(barrier.Centerline, 0.15, barrier.HeightMeters);

		foreach (PlacedPoint point in layout.Points)
		{
			(double radius, double top) = PointExtents(point.Source);
			IncludePoint(point.Position.X, point.Position.Z, radius, top);
		}

		foreach (PlacedPowerLine line in layout.PowerLines)
			IncludeLine(line.Centerline, 0.04, line.HeightMeters);

		foreach (PlacedBoundary boundary in layout.Boundaries)
			IncludeLine(boundary.Centerline, 0.2, 0.05);

		foreach (PlacedRoute route in layout.Routes)
			foreach (Vec3[] segment in route.Segments)
				IncludeLine(segment, 0.2, 0.2);

		foreach (PlacedRestriction restriction in layout.Restrictions)
			IncludePoint(restriction.Position.X, restriction.Position.Z, 0.4, 2.65);

		foreach (PlacedIndoorPassage passage in layout.IndoorPassages)
			IncludeLine(passage.Centerline, passage.WidthMeters * 0.5 + 0.12, 3.0);

		foreach (PlacedIndoorArea area in layout.IndoorAreas)
			IncludePolygon(area.Footprint, Math.Max(0, area.LevelMeters + 0.06));

		if (!hasGeometry)
		{
			var emptyInnerMin = new Vec3(-EmptyHalfExtent, -EmptyHalfExtent, 0);
			var emptyInnerMax = new Vec3(EmptyHalfExtent, EmptyHalfExtent, EmptyClearHeight);
			var emptyOuterMin = new Vec3(emptyInnerMin.X - Thickness, emptyInnerMin.Y - Thickness, -Thickness);
			var emptyOuterMax = new Vec3(emptyInnerMax.X + Thickness, emptyInnerMax.Y + Thickness, emptyInnerMax.Z + Thickness);
			ValidateBounds(emptyOuterMin, emptyOuterMax, options, profile, formatLabel);
			return new ShellGeometry(emptyOuterMin, emptyOuterMax, emptyInnerMin, emptyInnerMax, false);
		}

		// Output map space: X = east, Y = north, Z = height.
		double minXUnits = minX * unitsPerMeter;
		double maxXUnits = maxX * unitsPerMeter;
		double minYUnits = minNorth * unitsPerMeter;
		double maxYUnits = maxNorth * unitsPerMeter;
		double maxHeightUnits = maxHeight * unitsPerMeter;

		var shellInnerMin = new Vec3(minXUnits - Padding, minYUnits - Padding, 0);
		var shellInnerMax = new Vec3(maxXUnits + Padding, maxYUnits + Padding, maxHeightUnits + Padding);
		var shellOuterMin = new Vec3(shellInnerMin.X - Thickness, shellInnerMin.Y - Thickness, -Thickness);
		var shellOuterMax = new Vec3(shellInnerMax.X + Thickness, shellInnerMax.Y + Thickness, shellInnerMax.Z + Thickness);

		double required = MaxAbsCoordinate(shellOuterMin, shellOuterMax);
		if (required > profile.WorldLimit + 1e-6)
		{
			double maxGeometryAbs = Math.Max(
				Math.Max(Math.Abs(minXUnits), Math.Abs(maxXUnits)),
				Math.Max(Math.Max(Math.Abs(minYUnits), Math.Abs(maxYUnits)), maxHeightUnits));
			double available = profile.WorldLimit - Padding - Thickness;
			double suggestedScale = maxGeometryAbs > 0 ? options.Scale * available / maxGeometryAbs : options.Scale;
			double? suggested = null;
			string hint = " or choose a profile with a larger world bound";
			if (suggestedScale > 0 && suggestedScale < options.Scale)
			{
				double rounded = Math.Floor(suggestedScale * 1000) / 1000;
				if (rounded > 0)
				{
					suggested = rounded;
					hint = string.Create(CultureInfo.InvariantCulture, $"; try --scale {rounded:0.###}");
				}
			}
			string tilingHint = profile.Family == EngineFamily.GoldSrc
				? " or split the region with --tile auto"
				: string.Empty;
			throw new MapLimitException(
				$"{formatLabel} geometry exceeds the {profile.Name} world limit of ±{Vec3.Format(profile.WorldLimit)} units: the outer shell would reach {Vec3.Format(required)} units. Reduce --scale (currently {Vec3.Format(options.Scale)}){hint}{tilingHint}.",
				suggested);
		}

		return new ShellGeometry(shellOuterMin, shellOuterMax, shellInnerMin, shellInnerMax, true);
	}

	private static (double Radius, double Top) PointExtents(OsmPointFeature point)
	{
		(double radius, double top) = point.Kind switch
		{
			OsmPointKind.Crossing => (3.5, 0.2),
			OsmPointKind.BusStop or OsmPointKind.TramStop => (2.2, 2.6),
			OsmPointKind.Pole => (0.9, 8.0),
			OsmPointKind.TrafficSignals => (0.55, 5.0),
			OsmPointKind.RailwayCrossing => (1.6, 3.4),
			OsmPointKind.Gate => (1.5, 2.5),
			OsmPointKind.AmenityMarker => (1.2, 2.0),
			_ => (0.4, 2.65)
		};

		// "Everything else" props are built from shared boxes; derive the bound from them so
		// tall tagged features (masts, turbines, billboards) fit inside the sky shell.
		IReadOnlyList<PointPropPart> parts = PointPropBuilder.Build(point);
		if (parts.Count > 0)
		{
			radius = 0;
			top = 0;
			foreach (PointPropPart part in parts)
			{
				radius = Math.Max(radius, Math.Max(Math.Abs(part.LocalX), Math.Abs(part.LocalZ)) + Math.Max(part.SizeXMeters, part.SizeZMeters) * 0.5);
				top = Math.Max(top, part.BottomMeters + part.HeightMeters);
			}
		}

		return (radius, top);
	}

	private static void ValidateBounds(Vec3 outerMin, Vec3 outerMax, MapOptions options, TargetProfile profile, string formatLabel)
	{
		double required = MaxAbsCoordinate(outerMin, outerMax);
		if (required > profile.WorldLimit + 1e-6)
		{
			throw new MapLimitException(
				$"{formatLabel} geometry exceeds the {profile.Name} world limit of ±{Vec3.Format(profile.WorldLimit)} units (shell needs {Vec3.Format(required)} units).");
		}
	}

	private static double MaxAbsCoordinate(Vec3 min, Vec3 max)
	{
		return new[] { min.X, min.Y, min.Z, max.X, max.Y, max.Z }.Max(Math.Abs);
	}
}
