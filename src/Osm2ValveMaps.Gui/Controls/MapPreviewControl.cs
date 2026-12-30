using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Gui.Controls;

/// <summary>Read-only top-down map preview: buildings, clear area, outer shell, spawn/light markers, pan and zoom.</summary>
public sealed class MapPreviewControl : Control
{
	private const int HeightBuckets = 8;
	private const double ZoomBase = 1.15;

	private static readonly IBrush BackgroundBrush = Brush(13, 20, 28);
	private static readonly IBrush OuterShellBrush = new SolidColorBrush(Color.FromArgb(0x40, 30, 58, 95));
	private static readonly IBrush InnerAreaBrush = new SolidColorBrush(Color.FromArgb(0x38, 20, 40, 58));
	private static readonly IPen GridPen = new Pen(Brush(30, 44, 58), 1);
	private static readonly IPen OuterShellPen = new Pen(Brush(74, 144, 217), 2);
	private static readonly IPen InnerShellPen = new Pen(Brush(71, 107, 138), 1.5);
	private static readonly IPen LimitPen = new Pen(new SolidColorBrush(Color.FromArgb(0xAA, 248, 113, 113)), 1.5);
	private static readonly IPen MarkerPen = new Pen(Brush(11, 17, 24), 1.5);
	private static readonly IBrush SpawnBrush = Brush(74, 222, 128);
	private static readonly IBrush LightBrush = Brush(250, 204, 21);
	private static readonly IBrush TextBrush = Brush(199, 213, 227);
	private static readonly IBrush ScaleBarBackground = new SolidColorBrush(Color.FromArgb(0xB0, 13, 20, 24));

	private static readonly IBrush[] BuildingBrushes =
	[
		Brush(31, 78, 121),
		Brush(37, 99, 166),
		Brush(46, 134, 193),
		Brush(56, 163, 201),
		Brush(78, 201, 176),
		Brush(163, 217, 119),
		Brush(242, 193, 78),
		Brush(240, 138, 75)
	];
	private static readonly IBrush RoadBrush = Brush(180, 180, 180);
	private static readonly IBrush VegetationBrush = Brush(60, 140, 60);
	private static readonly IBrush WaterBrush = Brush(59, 130, 246);
	private static readonly IBrush LanduseBrush = Brush(78, 140, 87);
	private static readonly IBrush RailwayBrush = Brush(156, 163, 175);
	private static readonly IBrush BarrierBrush = Brush(161, 98, 7);
	private static readonly IBrush PowerLineBrush = Brush(251, 191, 36);
	private static readonly IBrush BoundaryBrush = Brush(232, 121, 249);
	private static readonly IBrush IndoorBrush = Brush(168, 85, 247);
	private static readonly IBrush RouteBrush = Brush(239, 68, 68);
	private static readonly IBrush RestrictionBrush = Brush(239, 68, 68);
	private static readonly IBrush PointFeatureBrush = Brush(245, 158, 11);
	private static readonly IPen WaterPen = new Pen(Brush(41, 98, 255), 1.5);
	private static readonly IPen RailwayPen = new Pen(Brush(130, 140, 155), 1.5);
	private static readonly IPen BarrierPen = new Pen(Brush(130, 80, 5), 1.5);
	private static readonly IPen BoundaryPen = new Pen(Brush(200, 100, 220), 1.5);
	private static readonly IPen PowerLinePen = new Pen(Brush(220, 170, 30), 1.25);
	private static readonly IPen IndoorPen = new Pen(Brush(140, 70, 220), 1.25);
	private static readonly IPen RoutePen = new Pen(Brush(200, 50, 50), 2.0);
	private static readonly IPen RestrictionPen = new Pen(Brush(200, 50, 50), 1.5);
	private static readonly IPen PointFeaturePen = new Pen(Brush(200, 130, 5), 1.5);

	public static readonly StyledProperty<ConversionPreview?> PreviewProperty =
		AvaloniaProperty.Register<MapPreviewControl, ConversionPreview?>(nameof(Preview));

	public ConversionPreview? Preview
	{
		get => GetValue(PreviewProperty);
		set => SetValue(PreviewProperty, value);
	}

	private Size _viewportSize;
	private Point _centerWorld;
	private double _pixelsPerUnit = 1;
	private double _fitPixelsPerUnit = 1;
	private bool _viewInitialized;
	private bool _hasUserView;
	private bool _isDragging;
	private Point _lastPointerPosition;
	private double _minTopUnits;
	private double _maxTopUnits;

	static MapPreviewControl()
	{
		AffectsRender<MapPreviewControl>(PreviewProperty);
	}

	public MapPreviewControl()
	{
		Focusable = true;
		ClipToBounds = true;
	}

	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
	{
		base.OnPropertyChanged(change);
		if (change.Property == PreviewProperty)
		{
			_viewInitialized = false;
			_hasUserView = false;
			_isDragging = false;
			ComputeHeightRange(Preview);
			InvalidateVisual();
		}
	}

	/// <summary>Fits the whole map into the control again.</summary>
	public void ResetView()
	{
		_viewInitialized = false;
		_hasUserView = false;
		_viewportSize = default;
		InvalidateVisual();
	}

	public override void Render(DrawingContext context)
	{
		base.Render(context);
		Size size = Bounds.Size;
		context.DrawRectangle(BackgroundBrush, null, new Rect(size));

		ConversionPreview? preview = Preview;
		if (preview is null || size.Width < 4 || size.Height < 4)
			return;

		if (!_viewInitialized || _viewportSize != size)
		{
			if (!_viewInitialized || !_hasUserView)
				ComputeFit(preview, size);
			_viewportSize = size;
			_viewInitialized = true;
		}

		if (!double.IsFinite(_pixelsPerUnit) || _pixelsPerUnit <= 0 || !double.IsFinite(_centerWorld.X) || !double.IsFinite(_centerWorld.Y))
			return;

		double width = size.Width;
		double height = size.Height;
		double visibleMinX = _centerWorld.X - width / (2 * _pixelsPerUnit);
		double visibleMaxX = _centerWorld.X + width / (2 * _pixelsPerUnit);
		double visibleMinY = _centerWorld.Y - height / (2 * _pixelsPerUnit);
		double visibleMaxY = _centerWorld.Y + height / (2 * _pixelsPerUnit);

		DrawGrid(context, size, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY);
		DrawWorldLimit(context, preview, size);
		DrawShell(context, preview.Shell, size);
		DrawWaterBodies(context, preview, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY, size);
		DrawLanduse(context, preview, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY, size);
		DrawRailways(context, preview, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY, size);
		DrawBarriers(context, preview, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY, size);
		DrawPowerLines(context, preview, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY, size);
		DrawBoundaries(context, preview, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY, size);
		DrawIndoor(context, preview, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY, size);
		DrawRoutes(context, preview, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY, size);
		DrawRoads(context, preview, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY, size);
		DrawVegetation(context, preview, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY, size);
		DrawBuildings(context, preview, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY, size);
		DrawRestrictions(context, preview, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY, size);
		DrawPointFeatures(context, preview, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY, size);
		DrawMarkers(context, preview.Shell, size);
		DrawScaleBar(context, preview, size);
	}

	private void ComputeHeightRange(ConversionPreview? preview)
	{
		_minTopUnits = 0;
		_maxTopUnits = 0;
		if (preview is null || preview.Buildings.Count == 0)
			return;

		double min = double.MaxValue;
		double max = double.MinValue;
		foreach (PreviewBuilding building in preview.Buildings)
		{
			min = Math.Min(min, building.TopUnits);
			max = Math.Max(max, building.TopUnits);
		}
		_minTopUnits = min;
		_maxTopUnits = max;
	}

	private void ComputeFit(ConversionPreview preview, Size size)
	{
		PreviewShell shell = preview.Shell;
		double minX = Math.Min(shell.OuterMinX, shell.InnerMinX);
		double maxX = Math.Max(shell.OuterMaxX, shell.InnerMaxX);
		double minY = Math.Min(shell.OuterMinY, shell.InnerMinY);
		double maxY = Math.Max(shell.OuterMaxY, shell.InnerMaxY);
		double worldWidth = Math.Max(maxX - minX, 1);
		double worldHeight = Math.Max(maxY - minY, 1);
		double padding = Math.Min(40, Math.Min(size.Width, size.Height) * 0.1);
		double availableWidth = Math.Max(size.Width - padding * 2, 1);
		double availableHeight = Math.Max(size.Height - padding * 2, 1);
		_pixelsPerUnit = Math.Min(availableWidth / worldWidth, availableHeight / worldHeight);
		if (!double.IsFinite(_pixelsPerUnit) || _pixelsPerUnit <= 0)
			_pixelsPerUnit = 1;
		_fitPixelsPerUnit = _pixelsPerUnit;
		_centerWorld = new Point((minX + maxX) * 0.5, (minY + maxY) * 0.5);
	}

	private Point WorldToScreen(double worldX, double worldY, Size size) =>
		new((worldX - _centerWorld.X) * _pixelsPerUnit + size.Width * 0.5,
			-(worldY - _centerWorld.Y) * _pixelsPerUnit + size.Height * 0.5);

	private Point ScreenToWorld(Point screen, Size size) =>
		new(_centerWorld.X + (screen.X - size.Width * 0.5) / _pixelsPerUnit,
			_centerWorld.Y - (screen.Y - size.Height * 0.5) / _pixelsPerUnit);

	private void DrawGrid(DrawingContext context, Size size, double minX, double maxX, double minY, double maxY)
	{
		double step = NiceStep(64 / _pixelsPerUnit);
		if (!double.IsFinite(step) || step <= 0)
			return;

		const int maxLines = 400;
		double startX = Math.Floor(minX / step) * step;
		int count = 0;
		for (double x = startX; x <= maxX && count < maxLines; x += step, count++)
		{
			double sx = WorldToScreen(x, minY, size).X;
			context.DrawLine(GridPen, new Point(sx, 0), new Point(sx, size.Height));
		}

		double startY = Math.Floor(minY / step) * step;
		count = 0;
		for (double y = startY; y <= maxY && count < maxLines; y += step, count++)
		{
			double sy = WorldToScreen(minX, y, size).Y;
			context.DrawLine(GridPen, new Point(0, sy), new Point(size.Width, sy));
		}
	}

	private void DrawShell(DrawingContext context, PreviewShell shell, Size size)
	{
		Point outerA = WorldToScreen(shell.OuterMinX, shell.OuterMinY, size);
		Point outerB = WorldToScreen(shell.OuterMaxX, shell.OuterMaxY, size);
		var outerRect = new Rect(Math.Min(outerA.X, outerB.X), Math.Min(outerA.Y, outerB.Y),
			Math.Abs(outerB.X - outerA.X), Math.Abs(outerB.Y - outerA.Y));
		context.DrawRectangle(OuterShellBrush, OuterShellPen, outerRect);

		Point innerA = WorldToScreen(shell.InnerMinX, shell.InnerMinY, size);
		Point innerB = WorldToScreen(shell.InnerMaxX, shell.InnerMaxY, size);
		var innerRect = new Rect(Math.Min(innerA.X, innerB.X), Math.Min(innerA.Y, innerB.Y),
			Math.Abs(innerB.X - innerA.X), Math.Abs(innerB.Y - innerA.Y));
		context.DrawRectangle(InnerAreaBrush, InnerShellPen, innerRect);
	}

	private void DrawWorldLimit(DrawingContext context, ConversionPreview preview, Size size)
	{
		if (!double.IsFinite(preview.WorldLimit) || preview.WorldLimit <= 0 || preview.WorldLimit > 1e9)
			return;

		Point a = WorldToScreen(-preview.WorldLimit, -preview.WorldLimit, size);
		Point b = WorldToScreen(preview.WorldLimit, preview.WorldLimit, size);
		var rect = new Rect(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(b.X - a.X), Math.Abs(b.Y - a.Y));
		if (rect.Intersects(new Rect(0, 0, size.Width, size.Height)))
			context.DrawRectangle(null, LimitPen, rect);
	}

	private void DrawBuildings(
		DrawingContext context,
		ConversionPreview preview,
		double visibleMinX,
		double visibleMaxX,
		double visibleMinY,
		double visibleMaxY,
		Size size)
	{
		if (preview.Buildings.Count == 0)
			return;

		var geometries = new StreamGeometry[HeightBuckets];
		var contexts = new StreamGeometryContext?[HeightBuckets];
		int visibleParts = 0;
		try
		{
			foreach (PreviewBuilding building in preview.Buildings)
			{
				int bucket = HeightBucket(building.TopUnits);
				foreach (IReadOnlyList<PreviewPoint> part in building.Parts)
				{
					if (part.Count < 3)
						continue;
					if (!PartIntersects(part, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY))
						continue;

					StreamGeometryContext? partContext = contexts[bucket];
					if (partContext is null)
					{
						var geometry = new StreamGeometry();
						geometries[bucket] = geometry;
						partContext = geometry.Open();
						contexts[bucket] = partContext;
					}

					Point first = WorldToScreen(part[0].X, part[0].Y, size);
					partContext.BeginFigure(first, true);
					for (int i = 1; i < part.Count; i++)
						partContext.LineTo(WorldToScreen(part[i].X, part[i].Y, size));
					partContext.EndFigure(true);
					visibleParts++;
				}
			}

			for (int i = 0; i < HeightBuckets; i++)
			{
				StreamGeometryContext? partContext = contexts[i];
				if (partContext is null)
					continue;
				partContext.Dispose();
				contexts[i] = null;
				context.DrawGeometry(BuildingBrushes[i], null, geometries[i]);
			}
		}
		finally
		{
			for (int i = 0; i < HeightBuckets; i++)
				contexts[i]?.Dispose();
		}

		_ = visibleParts;
	}

	private void DrawRoads(
		DrawingContext context,
		ConversionPreview preview,
		double visibleMinX,
		double visibleMaxX,
		double visibleMinY,
		double visibleMaxY,
		Size size)
	{
		if (preview.Roads.Count == 0)
			return;
		var geometry = new StreamGeometry();
		using (StreamGeometryContext partContext = geometry.Open())
		{
			foreach (PreviewRoad road in preview.Roads)
			{
				if (road.Centerline.Count < 2)
					continue;
				// Quick bounds check using the first and last point
				PreviewPoint first = road.Centerline[0];
				PreviewPoint last = road.Centerline[road.Centerline.Count - 1];
				if (first.X < visibleMinX && last.X < visibleMinX) continue;
				if (first.X > visibleMaxX && last.X > visibleMaxX) continue;
				if (first.Y < visibleMinY && last.Y < visibleMinY) continue;
				if (first.Y > visibleMaxY && last.Y > visibleMaxY) continue;
				
				Point screenFirst = WorldToScreen(first.X, first.Y, size);
				partContext.BeginFigure(screenFirst, false);
				for (int i = 1; i < road.Centerline.Count; i++)
				{
					Point screenPoint = WorldToScreen(road.Centerline[i].X, road.Centerline[i].Y, size);
					partContext.LineTo(screenPoint);
				}
				partContext.EndFigure(false);
			}
		}
		// Draw roads as lines with width based on road width
		// For simplicity, use a fixed pen width; could be enhanced to use variable width
		var roadPen = new Pen(RoadBrush, 1.5);
		context.DrawGeometry(null, roadPen, geometry);
	}
	private void DrawVegetation(
		DrawingContext context,
		ConversionPreview preview,
		double visibleMinX,
		double visibleMaxX,
		double visibleMinY,
		double visibleMaxY,
		Size size)
	{
		if (preview.Vegetation.Count == 0)
			return;
		foreach (PreviewVegetation veg in preview.Vegetation)
		{
			if (veg.Footprint is IReadOnlyList<PreviewPoint> footprint && footprint.Count >= 3)
			{
				// Draw vegetation as a filled polygon
				if (!PartIntersects(footprint, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY))
					continue;
				var geometry = new StreamGeometry();
				using (StreamGeometryContext partContext = geometry.Open())
				{
					Point first = WorldToScreen(footprint[0].X, footprint[0].Y, size);
					partContext.BeginFigure(first, true);
					for (int i = 1; i < footprint.Count; i++)
						partContext.LineTo(WorldToScreen(footprint[i].X, footprint[i].Y, size));
					partContext.EndFigure(true);
				}
				context.DrawGeometry(VegetationBrush, null, geometry);
			}
			else
			{
				// Draw single tree as a small circle
				if (veg.Position.X < visibleMinX || veg.Position.X > visibleMaxX ||
					veg.Position.Y < visibleMinY || veg.Position.Y > visibleMaxY)
					continue;
				Point center = WorldToScreen(veg.Position.X, veg.Position.Y, size);
				context.DrawEllipse(VegetationBrush, null, center, 2, 2);
			}
		}
	}

	private void DrawWaterBodies(
		DrawingContext context,
		ConversionPreview preview,
		double visibleMinX,
		double visibleMaxX,
		double visibleMinY,
		double visibleMaxY,
		Size size)
	{
		if (preview.WaterBodies.Count == 0)
			return;
		foreach (PreviewWaterBody water in preview.WaterBodies)
		{
			if (water.Footprint is { Count: >= 3 } footprint)
			{
				if (!PartIntersects(footprint, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY))
					continue;
				var geometry = new StreamGeometry();
				using (StreamGeometryContext partContext = geometry.Open())
				{
					Point first = WorldToScreen(footprint[0].X, footprint[0].Y, size);
					partContext.BeginFigure(first, true);
					for (int i = 1; i < footprint.Count; i++)
						partContext.LineTo(WorldToScreen(footprint[i].X, footprint[i].Y, size));
					partContext.EndFigure(true);
				}
				context.DrawGeometry(WaterBrush, WaterPen, geometry);
			}
			if (water.Centerline is { Count: >= 2 } centerline)
			{
				var geometry = new StreamGeometry();
				using (StreamGeometryContext partContext = geometry.Open())
				{
					Point first = WorldToScreen(centerline[0].X, centerline[0].Y, size);
					partContext.BeginFigure(first, false);
					for (int i = 1; i < centerline.Count; i++)
						partContext.LineTo(WorldToScreen(centerline[i].X, centerline[i].Y, size));
					partContext.EndFigure(false);
				}
				context.DrawGeometry(null, WaterPen, geometry);
			}
		}
	}

	private void DrawLanduse(
		DrawingContext context,
		ConversionPreview preview,
		double visibleMinX,
		double visibleMaxX,
		double visibleMinY,
		double visibleMaxY,
		Size size)
	{
		if (preview.Landuse.Count == 0)
			return;
		foreach (PreviewLanduse area in preview.Landuse)
		{
			if (area.Footprint.Count < 3)
				continue;
			if (!PartIntersects(area.Footprint, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY))
				continue;
			var geometry = new StreamGeometry();
			using (StreamGeometryContext partContext = geometry.Open())
			{
				Point first = WorldToScreen(area.Footprint[0].X, area.Footprint[0].Y, size);
				partContext.BeginFigure(first, true);
				for (int i = 1; i < area.Footprint.Count; i++)
					partContext.LineTo(WorldToScreen(area.Footprint[i].X, area.Footprint[i].Y, size));
				partContext.EndFigure(true);
			}
			// Use a semi-transparent brush for landuse
			var brush = new SolidColorBrush(Color.FromArgb(0x60, 78, 140, 87));
			context.DrawGeometry(brush, null, geometry);
		}
	}

	private void DrawRailways(
		DrawingContext context,
		ConversionPreview preview,
		double visibleMinX,
		double visibleMaxX,
		double visibleMinY,
		double visibleMaxY,
		Size size)
	{
		if (preview.Railways.Count == 0)
			return;
		var geometry = new StreamGeometry();
		using (StreamGeometryContext partContext = geometry.Open())
		{
			foreach (PreviewRailway railway in preview.Railways)
			{
				if (railway.Centerline.Count < 2)
					continue;
				PreviewPoint first = railway.Centerline[0];
				PreviewPoint last = railway.Centerline[railway.Centerline.Count - 1];
				if (first.X < visibleMinX && last.X < visibleMinX) continue;
				if (first.X > visibleMaxX && last.X > visibleMaxX) continue;
				if (first.Y < visibleMinY && last.Y < visibleMinY) continue;
				if (first.Y > visibleMaxY && last.Y > visibleMaxY) continue;

				Point screenFirst = WorldToScreen(first.X, first.Y, size);
				partContext.BeginFigure(screenFirst, false);
				for (int i = 1; i < railway.Centerline.Count; i++)
				{
					Point screenPoint = WorldToScreen(railway.Centerline[i].X, railway.Centerline[i].Y, size);
					partContext.LineTo(screenPoint);
				}
				partContext.EndFigure(false);
			}
		}
		context.DrawGeometry(null, RailwayPen, geometry);
	}

	private void DrawBarriers(
		DrawingContext context,
		ConversionPreview preview,
		double visibleMinX,
		double visibleMaxX,
		double visibleMinY,
		double visibleMaxY,
		Size size)
	{
		if (preview.Barriers.Count == 0)
			return;
		var geometry = new StreamGeometry();
		using (StreamGeometryContext partContext = geometry.Open())
		{
			foreach (PreviewBarrier barrier in preview.Barriers)
			{
				if (barrier.Centerline.Count < 2)
					continue;
				PreviewPoint first = barrier.Centerline[0];
				PreviewPoint last = barrier.Centerline[barrier.Centerline.Count - 1];
				if (first.X < visibleMinX && last.X < visibleMinX) continue;
				if (first.X > visibleMaxX && last.X > visibleMaxX) continue;
				if (first.Y < visibleMinY && last.Y < visibleMinY) continue;
				if (first.Y > visibleMaxY && last.Y > visibleMaxY) continue;

				Point screenFirst = WorldToScreen(first.X, first.Y, size);
				partContext.BeginFigure(screenFirst, false);
				for (int i = 1; i < barrier.Centerline.Count; i++)
				{
					Point screenPoint = WorldToScreen(barrier.Centerline[i].X, barrier.Centerline[i].Y, size);
					partContext.LineTo(screenPoint);
				}
				partContext.EndFigure(false);
			}
		}
		context.DrawGeometry(null, BarrierPen, geometry);
	}

	private void DrawPowerLines(
		DrawingContext context,
		ConversionPreview preview,
		double visibleMinX,
		double visibleMaxX,
		double visibleMinY,
		double visibleMaxY,
		Size size)
	{
		if (preview.PowerLines.Count == 0)
			return;
		var geometry = new StreamGeometry();
		using (StreamGeometryContext partContext = geometry.Open())
		{
			foreach (PreviewPowerLine line in preview.PowerLines)
			{
				if (line.Centerline.Count < 2)
					continue;
				PreviewPoint first = line.Centerline[0];
				PreviewPoint last = line.Centerline[line.Centerline.Count - 1];
				if (first.X < visibleMinX && last.X < visibleMinX) continue;
				if (first.X > visibleMaxX && last.X > visibleMaxX) continue;
				if (first.Y < visibleMinY && last.Y < visibleMinY) continue;
				if (first.Y > visibleMaxY && last.Y > visibleMaxY) continue;

				Point screenFirst = WorldToScreen(first.X, first.Y, size);
				partContext.BeginFigure(screenFirst, false);
				for (int i = 1; i < line.Centerline.Count; i++)
				{
					Point screenPoint = WorldToScreen(line.Centerline[i].X, line.Centerline[i].Y, size);
					partContext.LineTo(screenPoint);
				}
				partContext.EndFigure(false);
			}
		}
		context.DrawGeometry(null, PowerLinePen, geometry);
	}

	private void DrawBoundaries(
		DrawingContext context,
		ConversionPreview preview,
		double visibleMinX,
		double visibleMaxX,
		double visibleMinY,
		double visibleMaxY,
		Size size)
	{
		if (preview.Boundaries.Count == 0)
			return;
		var geometry = new StreamGeometry();
		using (StreamGeometryContext partContext = geometry.Open())
		{
			foreach (PreviewBoundary boundary in preview.Boundaries)
			{
				if (boundary.Centerline.Count < 2)
					continue;
				PreviewPoint first = boundary.Centerline[0];
				PreviewPoint last = boundary.Centerline[boundary.Centerline.Count - 1];
				if (first.X < visibleMinX && last.X < visibleMinX) continue;
				if (first.X > visibleMaxX && last.X > visibleMaxX) continue;
				if (first.Y < visibleMinY && last.Y < visibleMinY) continue;
				if (first.Y > visibleMaxY && last.Y > visibleMaxY) continue;

				Point screenFirst = WorldToScreen(first.X, first.Y, size);
				partContext.BeginFigure(screenFirst, false);
				for (int i = 1; i < boundary.Centerline.Count; i++)
				{
					Point screenPoint = WorldToScreen(boundary.Centerline[i].X, boundary.Centerline[i].Y, size);
					partContext.LineTo(screenPoint);
				}
				partContext.EndFigure(false);
			}
		}
		context.DrawGeometry(null, BoundaryPen, geometry);
	}

	private void DrawRoutes(
		DrawingContext context,
		ConversionPreview preview,
		double visibleMinX,
		double visibleMaxX,
		double visibleMinY,
		double visibleMaxY,
		Size size)
	{
		if (preview.Routes.Count == 0)
			return;
		var geometry = new StreamGeometry();
		using (StreamGeometryContext partContext = geometry.Open())
		{
			foreach (PreviewRoute route in preview.Routes)
			{
				foreach (IReadOnlyList<PreviewPoint> segment in route.Segments)
				{
					if (segment.Count < 2)
						continue;
					PreviewPoint first = segment[0];
					PreviewPoint last = segment[segment.Count - 1];
					if (first.X < visibleMinX && last.X < visibleMinX) continue;
					if (first.X > visibleMaxX && last.X > visibleMaxX) continue;
					if (first.Y < visibleMinY && last.Y < visibleMinY) continue;
					if (first.Y > visibleMaxY && last.Y > visibleMaxY) continue;

					Point screenFirst = WorldToScreen(first.X, first.Y, size);
					partContext.BeginFigure(screenFirst, false);
					for (int i = 1; i < segment.Count; i++)
					{
						Point screenPoint = WorldToScreen(segment[i].X, segment[i].Y, size);
						partContext.LineTo(screenPoint);
					}
					partContext.EndFigure(false);
				}
			}
		}
		context.DrawGeometry(null, RoutePen, geometry);
	}

	private void DrawRestrictions(
		DrawingContext context,
		ConversionPreview preview,
		double visibleMinX,
		double visibleMaxX,
		double visibleMinY,
		double visibleMaxY,
		Size size)
	{
		if (preview.Restrictions.Count == 0)
			return;
		foreach (PreviewRestriction restriction in preview.Restrictions)
		{
			if (restriction.Position.X < visibleMinX || restriction.Position.X > visibleMaxX ||
				restriction.Position.Y < visibleMinY || restriction.Position.Y > visibleMaxY)
				continue;
			Point center = WorldToScreen(restriction.Position.X, restriction.Position.Y, size);
			context.DrawEllipse(RestrictionBrush, RestrictionPen, center, 4, 4);
		}
	}

	private void DrawIndoor(
		DrawingContext context,
		ConversionPreview preview,
		double visibleMinX,
		double visibleMaxX,
		double visibleMinY,
		double visibleMaxY,
		Size size)
	{
		if (preview.IndoorPassages.Count > 0)
		{
			var geometry = new StreamGeometry();
			using (StreamGeometryContext partContext = geometry.Open())
			{
				foreach (PreviewIndoorPassage passage in preview.IndoorPassages)
				{
					if (passage.Centerline.Count < 2)
						continue;
					PreviewPoint first = passage.Centerline[0];
					PreviewPoint last = passage.Centerline[passage.Centerline.Count - 1];
					if (first.X < visibleMinX && last.X < visibleMinX) continue;
					if (first.X > visibleMaxX && last.X > visibleMaxX) continue;
					if (first.Y < visibleMinY && last.Y < visibleMinY) continue;
					if (first.Y > visibleMaxY && last.Y > visibleMaxY) continue;

					Point screenFirst = WorldToScreen(first.X, first.Y, size);
					partContext.BeginFigure(screenFirst, false);
					for (int i = 1; i < passage.Centerline.Count; i++)
					{
						Point screenPoint = WorldToScreen(passage.Centerline[i].X, passage.Centerline[i].Y, size);
						partContext.LineTo(screenPoint);
					}
					partContext.EndFigure(false);
				}
			}
			context.DrawGeometry(null, IndoorPen, geometry);
		}

		if (preview.IndoorAreas.Count > 0)
		{
			foreach (PreviewIndoorArea area in preview.IndoorAreas)
			{
				if (area.Footprint.Count < 3)
					continue;
				if (!PartIntersects(area.Footprint, visibleMinX, visibleMaxX, visibleMinY, visibleMaxY))
					continue;
				var geometry = new StreamGeometry();
				using (StreamGeometryContext partContext = geometry.Open())
				{
					Point first = WorldToScreen(area.Footprint[0].X, area.Footprint[0].Y, size);
					partContext.BeginFigure(first, true);
					for (int i = 1; i < area.Footprint.Count; i++)
						partContext.LineTo(WorldToScreen(area.Footprint[i].X, area.Footprint[i].Y, size));
					partContext.EndFigure(true);
				}
				var brush = new SolidColorBrush(Color.FromArgb(0x60, 168, 85, 247));
				context.DrawGeometry(brush, null, geometry);
			}
		}
	}

	private void DrawPointFeatures(
		DrawingContext context,
		ConversionPreview preview,
		double visibleMinX,
		double visibleMaxX,
		double visibleMinY,
		double visibleMaxY,
		Size size)
	{
		if (preview.PointFeatures.Count == 0)
			return;
		foreach (PreviewPointFeature point in preview.PointFeatures)
		{
			if (point.Position.X < visibleMinX || point.Position.X > visibleMaxX ||
				point.Position.Y < visibleMinY || point.Position.Y > visibleMaxY)
				continue;
			Point center = WorldToScreen(point.Position.X, point.Position.Y, size);
			context.DrawEllipse(PointFeatureBrush, PointFeaturePen, center, 3, 3);
		}
	}

	private int HeightBucket(double topUnits)
	{
		if (_maxTopUnits <= _minTopUnits)
			return HeightBuckets / 2;
		double t = Math.Clamp((topUnits - _minTopUnits) / (_maxTopUnits - _minTopUnits), 0, 1);
		return Math.Clamp((int)Math.Round(t * (HeightBuckets - 1)), 0, HeightBuckets - 1);
	}

	private static bool PartIntersects(IReadOnlyList<PreviewPoint> part, double minX, double maxX, double minY, double maxY)
	{
		double partMinX = double.MaxValue, partMaxX = double.MinValue;
		double partMinY = double.MaxValue, partMaxY = double.MinValue;
		foreach (PreviewPoint point in part)
		{
			if (point.X < partMinX) partMinX = point.X;
			if (point.X > partMaxX) partMaxX = point.X;
			if (point.Y < partMinY) partMinY = point.Y;
			if (point.Y > partMaxY) partMaxY = point.Y;
		}
		return partMaxX >= minX && partMinX <= maxX && partMaxY >= minY && partMinY <= maxY;
	}

	private void DrawMarkers(DrawingContext context, PreviewShell shell, Size size)
	{
		Point light = WorldToScreen(shell.LightX, shell.LightY, size);
		Point spawn = WorldToScreen(shell.SpawnX, shell.SpawnY, size);
		bool colliding = Math.Abs(light.X - spawn.X) < 20 && Math.Abs(light.Y - spawn.Y) < 20;

		if (IsNearViewport(light, size, 24))
		{
			context.DrawEllipse(LightBrush, MarkerPen, light, 6, 6);
			context.DrawLine(MarkerPen, new Point(light.X - 10, light.Y), new Point(light.X - 8, light.Y));
			context.DrawLine(MarkerPen, new Point(light.X + 8, light.Y), new Point(light.X + 10, light.Y));
			context.DrawLine(MarkerPen, new Point(light.X, light.Y - 10), new Point(light.X, light.Y - 8));
			context.DrawLine(MarkerPen, new Point(light.X, light.Y + 8), new Point(light.X, light.Y + 10));
			DrawLabel(context, "Light", new Point(light.X + 11, light.Y + (colliding ? -18 : -7)), LightBrush);
		}

		if (IsNearViewport(spawn, size, 24))
		{
			context.DrawEllipse(SpawnBrush, MarkerPen, spawn, 6, 6);
			DrawLabel(context, "Spawn", new Point(spawn.X + 11, spawn.Y + (colliding ? 4 : -7)), SpawnBrush);
		}
	}

	private static bool IsNearViewport(Point point, Size size, double margin) =>
		point.X >= -margin && point.X <= size.Width + margin && point.Y >= -margin && point.Y <= size.Height + margin;

	private void DrawScaleBar(DrawingContext context, ConversionPreview preview, Size size)
	{
		if (preview.UnitsPerMeter <= 0 || !double.IsFinite(preview.UnitsPerMeter))
			return;

		double units = NiceFloor(90 / _pixelsPerUnit);
		double pixels = units * _pixelsPerUnit;
		if (!double.IsFinite(pixels) || pixels <= 0)
			return;

		double x = 16;
		double y = size.Height - 20;
		double meters = units / preview.UnitsPerMeter;
		string label = string.Create(CultureInfo.InvariantCulture, $"{units:0.###} units ({meters:0.##} m)");
		var text = CreateText(label, TextBrush, 11);
		var backgroundRect = new Rect(x - 6, y - text.Height - 10, Math.Max(pixels, text.Width) + 12, text.Height + 26);
		context.DrawRectangle(ScaleBarBackground, null, backgroundRect);
		context.DrawLine(new Pen(TextBrush, 2), new Point(x, y), new Point(x + pixels, y));
		context.DrawLine(new Pen(TextBrush, 2), new Point(x, y - 4), new Point(x, y + 4));
		context.DrawLine(new Pen(TextBrush, 2), new Point(x + pixels, y - 4), new Point(x + pixels, y + 4));
		context.DrawText(text, new Point(x, y - text.Height - 7));
	}

	private static void DrawLabel(DrawingContext context, string text, Point origin, IBrush brush)
	{
		context.DrawText(CreateText(text, brush, 12, FontWeight.SemiBold), origin);
	}

	private static FormattedText CreateText(string text, IBrush brush, double fontSize, FontWeight? weight = null)
	{
		var typeface = new Typeface(FontFamily.Default, FontStyle.Normal, weight ?? FontWeight.Normal, FontStretch.Normal);
		return new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, fontSize, brush);
	}

	private static double NiceStep(double raw)
	{
		if (!double.IsFinite(raw) || raw <= 0)
			return 1;
		double exponent = Math.Pow(10, Math.Floor(Math.Log10(raw)));
		double fraction = raw / exponent;
		double nice = fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 5 ? 5 : 10;
		return nice * exponent;
	}

	private static double NiceFloor(double raw)
	{
		if (!double.IsFinite(raw) || raw <= 0)
			return 1;
		double exponent = Math.Pow(10, Math.Floor(Math.Log10(raw)));
		double fraction = raw / exponent;
		double nice = fraction >= 5 ? 5 : fraction >= 2 ? 2 : 1;
		return nice * exponent;
	}

	private static SolidColorBrush Brush(byte r, byte g, byte b) => new(Color.FromRgb(r, g, b));

	protected override void OnPointerPressed(PointerPressedEventArgs e)
	{
		base.OnPointerPressed(e);
		if (Preview is null)
			return;

		if (e.ClickCount >= 2)
		{
			ResetView();
			e.Handled = true;
			return;
		}

		PointerPoint point = e.GetCurrentPoint(this);
		if (!point.Properties.IsLeftButtonPressed)
			return;

		Focus();
		_isDragging = true;
		_lastPointerPosition = e.GetPosition(this);
		e.Pointer.Capture(this);
		e.Handled = true;
	}

	protected override void OnPointerMoved(PointerEventArgs e)
	{
		base.OnPointerMoved(e);
		if (!_isDragging || Preview is null)
			return;

		Point position = e.GetPosition(this);
		double dx = position.X - _lastPointerPosition.X;
		double dy = position.Y - _lastPointerPosition.Y;
		_lastPointerPosition = position;

		if (_pixelsPerUnit > 0 && double.IsFinite(_pixelsPerUnit))
		{
			_centerWorld = new Point(_centerWorld.X - dx / _pixelsPerUnit, _centerWorld.Y - dy / _pixelsPerUnit);
			_hasUserView = true;
			InvalidateVisual();
		}
		e.Handled = true;
	}

	protected override void OnPointerReleased(PointerReleasedEventArgs e)
	{
		base.OnPointerReleased(e);
		if (!_isDragging)
			return;

		_isDragging = false;
		e.Pointer.Capture(null);
		e.Handled = true;
	}

	protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
	{
		base.OnPointerCaptureLost(e);
		_isDragging = false;
	}

	protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
	{
		base.OnPointerWheelChanged(e);
		if (Preview is null || e.Delta.Y == 0)
			return;

		Size size = Bounds.Size;
		if (size.Width <= 0 || size.Height <= 0 || _pixelsPerUnit <= 0)
			return;

		Point pointer = e.GetPosition(this);
		Point worldBefore = ScreenToWorld(pointer, size);
		double factor = Math.Pow(ZoomBase, e.Delta.Y);
		double minScale = _fitPixelsPerUnit > 0 ? _fitPixelsPerUnit * 0.02 : _pixelsPerUnit * 0.02;
		double maxScale = _fitPixelsPerUnit > 0 ? _fitPixelsPerUnit * 500 : _pixelsPerUnit * 500;
		double newScale = Math.Clamp(_pixelsPerUnit * factor, minScale, maxScale);
		if (!double.IsFinite(newScale) || newScale <= 0)
			return;

		_pixelsPerUnit = newScale;
		_centerWorld = new Point(
			worldBefore.X - (pointer.X - size.Width * 0.5) / _pixelsPerUnit,
			worldBefore.Y - (pointer.Y - size.Height * 0.5) / _pixelsPerUnit);
		_hasUserView = true;
		InvalidateVisual();
		e.Handled = true;
	}
}
