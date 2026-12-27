using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Gui.Controls;

/// <summary>
/// Orbitable orthographic 3D preview. Renders every imported OSM layer (buildings, roads,
/// water, landuse, vegetation, point features, power lines, railways, barriers, boundaries,
/// routes, indoor mapping, shell, spawn and light) with layer-specific colours.
/// Drag to orbit 360 degrees and tilt; Shift/right/middle-drag to pan; wheel to zoom;
/// double-click to reset the view.
/// </summary>
public sealed class Building3DPreviewControl : Control
{
	private const double DefaultYaw = Math.PI / 4;
	private const double DefaultPitch = 0.52;
	private const double MinPitch = 0.08;
	private const double MaxPitch = 1.5;
	private const double ZoomBase = 1.15;

	private static readonly IBrush Background = Rgb(13, 20, 28);
	private static readonly IPen OutlinePen = new Pen(new SolidColorBrush(Color.FromArgb(0x55, 0xC7, 0xE3, 0xF0)), 0.8);
	private static readonly IPen MarkerPen = new Pen(new SolidColorBrush(Color.FromRgb(11, 17, 24)), 1.25);
	private static readonly IBrush RoadBrush = Rgb(180, 180, 180);
	private static readonly IBrush WaterBrush = Rgb(59, 130, 246);
	private static readonly IBrush RailwayBrush = Rgb(156, 163, 175);
	private static readonly IBrush BarrierBrush = Rgb(161, 98, 7);
	private static readonly IBrush PowerLineBrush = Rgb(251, 191, 36);
	private static readonly IBrush BoundaryBrush = Rgb(232, 121, 249);
	private static readonly IBrush IndoorBrush = Rgb(192, 132, 252);
	private static readonly IBrush RestrictionBrush = Rgb(239, 68, 68);
	private static readonly IBrush SpawnBrush = Rgb(74, 222, 128);
	private static readonly IBrush LightBrush = Rgb(250, 204, 21);
	private static readonly IPen ShellOuterPen = new Pen(new SolidColorBrush(Color.FromArgb(0xDD, 74, 144, 217)), 1.5);
	private static readonly IPen ShellInnerPen = new Pen(new SolidColorBrush(Color.FromArgb(0x99, 127, 158, 181)), 1);

	private static readonly Color[] BuildingPalette =
	[
		RgbColor(31, 78, 121),
		RgbColor(37, 99, 166),
		RgbColor(46, 134, 193),
		RgbColor(56, 163, 201),
		RgbColor(78, 201, 176),
		RgbColor(163, 217, 119),
		RgbColor(242, 193, 78),
		RgbColor(240, 138, 75)
	];

	private static readonly Color[] LanduseFallbackPalette =
	[
		RgbColor(107, 114, 128),
		RgbColor(138, 154, 91),
		RgbColor(124, 111, 100),
		RgbColor(107, 91, 115),
		RgbColor(79, 122, 99),
		RgbColor(122, 111, 160)
	];

	// Normalized directional light (from above, north-west).
	private const double LightX = -0.349;
	private const double LightY = 0.848;
	private const double LightZ = 0.399;

	public static readonly StyledProperty<ConversionPreview?> PreviewProperty =
		AvaloniaProperty.Register<Building3DPreviewControl, ConversionPreview?>(nameof(Preview));

	public ConversionPreview? Preview
	{
		get => GetValue(PreviewProperty);
		set => SetValue(PreviewProperty, value);
	}

	private readonly Dictionary<uint, IBrush> _brushes = new();
	private readonly Dictionary<(uint Color, int Width, bool Dashed), IPen> _pens = new();
	private Scene3D? _scene;
	private double _yaw = DefaultYaw;
	private double _pitch = DefaultPitch;
	private double _zoom = 1;
	private Vector _pan;
	private DragMode _dragMode;
	private Point _lastPointer;

	static Building3DPreviewControl() => AffectsRender<Building3DPreviewControl>(PreviewProperty);

	public Building3DPreviewControl()
	{
		Focusable = true;
		ClipToBounds = true;
	}

	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
	{
		base.OnPropertyChanged(change);
		if (change.Property == PreviewProperty)
		{
			_scene = Preview is null ? null : BuildScene(Preview);
			ResetView();
		}
	}

	/// <summary>Restores the default orbit, pitch, zoom, and pan.</summary>
	public void ResetView()
	{
		_yaw = DefaultYaw;
		_pitch = DefaultPitch;
		_zoom = 1;
		_pan = default;
		_dragMode = DragMode.None;
		InvalidateVisual();
	}

	/// <summary>Number of ground patches drawn (landuse, vegetation, water, indoor areas).</summary>
	public int GroundFaceCount => _scene?.GroundFaces.Count ?? 0;

	/// <summary>Number of ground-level lines drawn (roads, waterways, railways).</summary>
	public int GroundLineCount => _scene?.GroundLines.Count ?? 0;

	/// <summary>Number of solid extruded faces drawn (buildings, barriers).</summary>
	public int SolidFaceCount => _scene?.SolidFaces.Count ?? 0;

	/// <summary>Number of elevated lines drawn (power lines, boundaries, indoor passages, routes).</summary>
	public int ElevatedLineCount => _scene?.ElevatedLines.Count ?? 0;

	/// <summary>Number of markers drawn (trees, point features, restrictions, spawn, light).</summary>
	public int MarkerCount => _scene?.Markers.Count ?? 0;

	public override void Render(DrawingContext context)
	{
		base.Render(context);
		Size size = Bounds.Size;
		context.DrawRectangle(Background, null, new Rect(size));
		Scene3D? scene = _scene;
		if (scene is null || size.Width < 4 || size.Height < 4)
			return;

		double cosY = Math.Cos(_yaw);
		double sinY = Math.Sin(_yaw);
		double cosP = Math.Cos(_pitch);
		double sinP = Math.Sin(_pitch);
		double camX = sinY * cosP;
		double camY = sinP;
		double camZ = cosY * cosP;

		double radius = Math.Max(scene.Radius, 1e-6);
		double fitScale = Math.Min(size.Width, size.Height) * 0.44 / radius;
		double scale = fitScale * _zoom;
		if (!double.IsFinite(scale) || scale <= 0)
			return;

		double halfW = size.Width * 0.5;
		double halfH = size.Height * 0.5;
		double cx = scene.CenterX;
		double cy = scene.CenterY;
		double cz = scene.CenterZ;
		double panX = _pan.X;
		double panY = _pan.Y;

		Point Project(V3 p)
		{
			double vx = p.X - cx;
			double vy = p.Y - cy;
			double vz = p.Z - cz;
			double rx = vx * cosY - vz * sinY;
			double rz = vx * sinY + vz * cosY;
			double up = vy * cosP - rz * sinP;
			return new Point(halfW + panX + rx * scale, halfH + panY - up * scale);
		}

		double Depth(V3 p)
		{
			double vx = p.X - cx;
			double vy = p.Y - cy;
			double vz = p.Z - cz;
			double rz = vx * sinY + vz * cosY;
			return vy * sinP + rz * cosP;
		}

		// 1. Ground patches (landuse, vegetation, water, indoor areas) in layer order.
		foreach (Face3D face in scene.GroundFaces)
			DrawFace(context, face, face.Points, Project, camX, camY, camZ, cull: false);

		// 2. Ground-level line features (roads, waterways, railways, routes).
		foreach (Line3D line in scene.GroundLines)
			DrawLine(context, line, Project, scale);

		// 3. Shell outline.
		DrawShell(context, scene, Project);

		// 4. Solid 3D faces (buildings, barriers) sorted back-to-front.
		var faces = new List<ProjectedFace>(scene.SolidFaces.Count);
		foreach (Face3D face in scene.SolidFaces)
		{
			if (face.Normal.X * camX + face.Normal.Y * camY + face.Normal.Z * camZ <= 0)
				continue;
			var projected = new Point[face.Points.Length];
			bool valid = true;
			for (int i = 0; i < face.Points.Length; i++)
			{
				Point point = Project(face.Points[i]);
				if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
				{
					valid = false;
					break;
				}
				projected[i] = point;
			}
			if (!valid)
				continue;
			faces.Add(new ProjectedFace(Depth(face.Centroid), projected, face.Fill));
		}
		faces.Sort((a, b) => a.Depth.CompareTo(b.Depth));
		foreach (ProjectedFace face in faces)
			DrawProjectedFace(context, face.Points, face.Fill);

		// 5. Elevated line features (power lines, boundaries, indoor passages).
		foreach (Line3D line in scene.ElevatedLines)
			DrawLine(context, line, Project, scale);

		// 6. Markers (trees, point features, restrictions, spawn, light).
		foreach (Marker3D marker in scene.Markers)
		{
			Point point = Project(marker.Position);
			if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
				continue;
			double r = marker.RadiusUnits > 0 ? Math.Max(2, marker.RadiusUnits * scale) : marker.RadiusPixels;
			context.DrawEllipse(GetBrush(marker.Color), MarkerPen, point, r, r);
		}
	}

	private void DrawFace(
		DrawingContext context,
		Face3D face,
		V3[] points,
		Func<V3, Point> project,
		double camX,
		double camY,
		double camZ,
		bool cull)
	{
		if (cull && face.Normal.X * camX + face.Normal.Y * camY + face.Normal.Z * camZ <= 0)
			return;
		var projected = new Point[points.Length];
		for (int i = 0; i < points.Length; i++)
		{
			Point p = project(points[i]);
			if (!double.IsFinite(p.X) || !double.IsFinite(p.Y))
				return;
			projected[i] = p;
		}
		DrawProjectedFace(context, projected, face.Fill);
	}

	private void DrawProjectedFace(DrawingContext context, Point[] points, Color fill)
	{
		if (points.Length < 3)
			return;
		var geometry = new StreamGeometry();
		using (StreamGeometryContext g = geometry.Open())
		{
			g.BeginFigure(points[0], true);
			for (int i = 1; i < points.Length; i++)
				g.LineTo(points[i]);
			g.EndFigure(true);
		}
		context.DrawGeometry(GetBrush(fill), OutlinePen, geometry);
	}

	private void DrawLine(DrawingContext context, Line3D line, Func<V3, Point> project, double scale)
	{
		if (line.Points.Length < 2)
			return;
		double widthPx = line.WidthUnits > 0 ? Math.Clamp(line.WidthUnits * scale, 1, 80) : line.FixedPixels;
		IPen pen = GetPen(line.Color, widthPx, line.Dashed);
		Point previous = project(line.Points[0]);
		for (int i = 1; i < line.Points.Length; i++)
		{
			Point current = project(line.Points[i]);
			if (double.IsFinite(previous.X) && double.IsFinite(previous.Y) && double.IsFinite(current.X) && double.IsFinite(current.Y))
				context.DrawLine(pen, previous, current);
			previous = current;
		}
	}

	private void DrawShell(DrawingContext context, Scene3D scene, Func<V3, Point> project)
	{
		Way3D[] ways = scene.ShellOuter;
		for (int w = 0; w < ways.Length; w++)
		{
			IPen pen = w == 0 ? ShellOuterPen : ShellInnerPen;
			V3[] points = ways[w].Points;
			Point previous = project(points[0]);
			for (int i = 1; i < points.Length; i++)
			{
				Point current = project(points[i]);
				context.DrawLine(pen, previous, current);
				previous = current;
			}
			context.DrawLine(pen, previous, project(points[0]));
		}
	}

	private IBrush GetBrush(Color color)
	{
		uint key = ((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B;
		if (!_brushes.TryGetValue(key, out IBrush? brush))
		{
			brush = new SolidColorBrush(color);
			_brushes[key] = brush;
		}
		return brush;
	}

	private IPen GetPen(Color color, double width, bool dashed)
	{
		int widthKey = (int)Math.Round(width * 4);
		uint key = (((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B);
		var cacheKey = (key, widthKey, dashed);
		if (!_pens.TryGetValue(cacheKey, out IPen? pen))
		{
			pen = new Pen(GetBrush(color), widthKey / 4.0, dashed ? new DashStyle(new double[] { 4, 3 }, 0) : null);
			_pens[cacheKey] = pen;
		}
		return pen;
	}

	protected override void OnPointerPressed(PointerPressedEventArgs e)
	{
		base.OnPointerPressed(e);
		if (e.ClickCount == 2)
		{
			ResetView();
			e.Handled = true;
			return;
		}
		PointerPoint point = e.GetCurrentPoint(this);
		bool pan = point.Properties.IsRightButtonPressed
			|| point.Properties.IsMiddleButtonPressed
			|| (point.Properties.IsLeftButtonPressed && e.KeyModifiers.HasFlag(KeyModifiers.Shift));
		if (pan || point.Properties.IsLeftButtonPressed)
		{
			_dragMode = pan ? DragMode.Pan : DragMode.Rotate;
			_lastPointer = e.GetPosition(this);
			e.Pointer.Capture(this);
			e.Handled = true;
		}
	}

	protected override void OnPointerMoved(PointerEventArgs e)
	{
		base.OnPointerMoved(e);
		if (_dragMode == DragMode.None)
			return;
		Point current = e.GetPosition(this);
		Vector delta = current - _lastPointer;
		_lastPointer = current;
		if (_dragMode == DragMode.Rotate)
		{
			_yaw += delta.X * 0.01;
			_pitch = Math.Clamp(_pitch - delta.Y * 0.01, MinPitch, MaxPitch);
		}
		else
		{
			_pan += delta;
		}
		InvalidateVisual();
	}

	protected override void OnPointerReleased(PointerReleasedEventArgs e)
	{
		base.OnPointerReleased(e);
		_dragMode = DragMode.None;
		e.Pointer.Capture(null);
	}

	protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
	{
		base.OnPointerCaptureLost(e);
		_dragMode = DragMode.None;
	}

	protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
	{
		base.OnPointerWheelChanged(e);
		_zoom = Math.Clamp(_zoom * Math.Pow(ZoomBase, e.Delta.Y), 0.02, 100);
		InvalidateVisual();
		e.Handled = true;
	}

	// ---- Scene construction -------------------------------------------------------------

	private static Scene3D BuildScene(ConversionPreview preview)
	{
		var scene = new Scene3D();
		double upm = preview.UnitsPerMeter > 0 ? preview.UnitsPerMeter : 1;
		double ground = 0.05 * upm;

		void Include(double x, double y, double z)
		{
			if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(z))
				return;
			if (!scene.HasBounds)
			{
				scene.MinX = scene.MaxX = x;
				scene.MinY = scene.MaxY = y;
				scene.MinZ = scene.MaxZ = z;
				scene.HasBounds = true;
				return;
			}
			scene.MinX = Math.Min(scene.MinX, x);
			scene.MaxX = Math.Max(scene.MaxX, x);
			scene.MinY = Math.Min(scene.MinY, y);
			scene.MaxY = Math.Max(scene.MaxY, y);
			scene.MinZ = Math.Min(scene.MinZ, z);
			scene.MaxZ = Math.Max(scene.MaxZ, z);
		}

		// Landuse polygons.
		foreach (PreviewLanduse area in preview.Landuse)
		{
			AddGroundFace(scene, area.Footprint, ground, LanduseColor(area.Landuse), Include);
		}

		// Vegetation: polygons as ground patches, trees as elevated markers.
		double treeHeight = 4.5 * upm;
		foreach (PreviewVegetation veg in preview.Vegetation)
		{
			Color color = VegetationColor(veg.Type);
			if (veg.Footprint is { Count: >= 3 } footprint)
			{
				AddGroundFace(scene, footprint, ground + 0.02 * upm, color, Include);
			}
			else
			{
				double radius = 2.2 * upm;
				var position = new V3(veg.Position.X, treeHeight + (veg.Type == VegetationType.Tree ? 0 : 0), veg.Position.Y);
				scene.Markers.Add(new Marker3D(position, color, radius, 2.5));
				Include(position.X, position.Y, position.Z);
			}
		}

		// Water bodies.
		foreach (PreviewWaterBody water in preview.WaterBodies)
		{
			if (water.Footprint is { Count: >= 3 } footprint)
				AddGroundFace(scene, footprint, ground + 0.03 * upm, RgbColor(59, 130, 246), Include);
			if (water.Centerline is { Count: >= 2 } centerline)
			{
				V3[] points = ToWorld(centerline, ground + 0.04 * upm, Include);
				scene.GroundLines.Add(new Line3D(points, RgbColor(59, 130, 246), Math.Max(water.WidthUnits, upm * 0.5), 2, false));
			}
		}

		// Roads.
		foreach (PreviewRoad road in preview.Roads)
		{
			if (road.Centerline.Count < 2)
				continue;
			V3[] points = ToWorld(road.Centerline, ground + 0.01 * upm, Include);
			scene.GroundLines.Add(new Line3D(points, RgbColor(180, 180, 180), Math.Max(road.WidthUnits, upm * 0.35), 1.5, false));
		}

		// Railways.
		foreach (PreviewRailway railway in preview.Railways)
		{
			if (railway.Centerline.Count < 2)
				continue;
			V3[] points = ToWorld(railway.Centerline, ground + 0.05 * upm, Include);
			scene.GroundLines.Add(new Line3D(points, RgbColor(156, 163, 175), Math.Max(railway.GaugeUnits * 2.4, upm * 0.6), 2.5, false));
		}

		// Routes (public transport relations).
		foreach (PreviewRoute route in preview.Routes)
		{
			Color color = RouteColor(route.RouteType);
			foreach (IReadOnlyList<PreviewPoint> segment in route.Segments)
			{
				if (segment.Count < 2)
					continue;
				V3[] points = ToWorld(segment, ground + 0.15 * upm, Include);
				scene.ElevatedLines.Add(new Line3D(points, color, 0, 2.5, false));
			}
		}

		// Buildings.
		double minTop = double.MaxValue;
		double maxTop = double.MinValue;
		foreach (PreviewBuilding building in preview.Buildings)
		{
			minTop = Math.Min(minTop, building.TopUnits);
			maxTop = Math.Max(maxTop, building.TopUnits);
		}
		foreach (PreviewBuilding building in preview.Buildings)
		{
			int bucket = 0;
			if (maxTop > minTop)
			{
				double t = Math.Clamp((building.TopUnits - minTop) / (maxTop - minTop), 0, 1);
				bucket = Math.Clamp((int)Math.Round(t * (BuildingPalette.Length - 1)), 0, BuildingPalette.Length - 1);
			}
			else
			{
				bucket = BuildingPalette.Length / 2;
			}
			Color roofColor = BuildingPalette[bucket];
			foreach (IReadOnlyList<PreviewPoint> part in building.Parts)
			{
				if (part.Count < 3)
					continue;
				List<PreviewPoint> ring = EnsureCounterClockwise(part);
				double area = SignedArea(ring);
				if (Math.Abs(area) < 1e-9)
					continue;
				var topPoints = new V3[ring.Count];
				var bottomPoints = new V3[ring.Count];
				for (int i = 0; i < ring.Count; i++)
				{
					topPoints[i] = new V3(ring[i].X, building.TopUnits, ring[i].Y);
					bottomPoints[i] = new V3(ring[i].X, building.BottomUnits, ring[i].Y);
					Include(ring[i].X, building.TopUnits, ring[i].Y);
					Include(ring[i].X, building.BottomUnits, ring[i].Y);
				}
				AddSolidFace(scene, topPoints, new V3(0, 1, 0), LitColor(roofColor, 0, 1, 0));
				if (building.TopUnits <= building.BottomUnits)
					continue;
				for (int i = 0; i < ring.Count; i++)
				{
					int j = (i + 1) % ring.Count;
					double dx = ring[j].X - ring[i].X;
					double dz = ring[j].Y - ring[i].Y;
					double length = Math.Sqrt(dx * dx + dz * dz);
					if (length < 1e-9)
						continue;
					double nx = dz / length;
					double nz = -dx / length;
					V3[] wall = [bottomPoints[i], bottomPoints[j], topPoints[j], topPoints[i]];
					AddSolidFace(scene, wall, new V3(nx, 0, nz), LitColor(roofColor, nx, 0, nz));
				}
			}
		}

		// Barriers extruded to their height.
		foreach (PreviewBarrier barrier in preview.Barriers)
		{
			if (barrier.Centerline.Count < 2)
				continue;
			double height = Math.Max(barrier.HeightUnits, 0.2 * upm);
			for (int i = 0; i + 1 < barrier.Centerline.Count; i++)
			{
				PreviewPoint a = barrier.Centerline[i];
				PreviewPoint b = barrier.Centerline[i + 1];
				double dx = b.X - a.X;
				double dz = b.Y - a.Y;
				double length = Math.Sqrt(dx * dx + dz * dz);
				if (length < 1e-9)
					continue;
				double nx = dz / length;
				double nz = -dx / length;
				var bottomA = new V3(a.X, 0, a.Y);
				var bottomB = new V3(b.X, 0, b.Y);
				var topA = new V3(a.X, height, a.Y);
				var topB = new V3(b.X, height, b.Y);
				Color baseColor = RgbColor(161, 98, 7);
				AddSolidFace(scene, [bottomA, bottomB, topB, topA], new V3(nx, 0, nz), LitColor(baseColor, nx, 0, nz));
				AddSolidFace(scene, [bottomB, bottomA, topA, topB], new V3(-nx, 0, -nz), LitColor(baseColor, -nx, 0, -nz));
				Include(a.X, 0, a.Y);
				Include(a.X, height, a.Y);
				Include(b.X, 0, b.Y);
				Include(b.X, height, b.Y);
			}
		}

		// Indoor mapping: passages as elevated ribbons and areas as floor patches.
		foreach (PreviewIndoorPassage passage in preview.IndoorPassages)
		{
			if (passage.Centerline.Count < 2)
				continue;
			V3[] points = ToWorld(passage.Centerline, 1.0 * upm, Include);
			scene.ElevatedLines.Add(new Line3D(points, RgbColor(168, 85, 247), Math.Max(passage.WidthUnits, upm * 0.6), 2, false));
		}
		foreach (PreviewIndoorArea area in preview.IndoorAreas)
		{
			AddGroundFace(scene, area.Footprint, Math.Max(area.LevelUnits, 0) + 0.08 * upm, RgbColor(192, 132, 252), Include);
		}

		// Overhead power lines.
		foreach (PreviewPowerLine line in preview.PowerLines)
		{
			if (line.Centerline.Count < 2)
				continue;
			V3[] points = ToWorld(line.Centerline, line.HeightUnits, Include);
			scene.ElevatedLines.Add(new Line3D(points, RgbColor(251, 191, 36), 0, 1.75, false));
		}

		// Boundaries.
		foreach (PreviewBoundary boundary in preview.Boundaries)
		{
			if (boundary.Centerline.Count < 2)
				continue;
			V3[] points = ToWorld(boundary.Centerline, ground + 0.2 * upm, Include);
			scene.ElevatedLines.Add(new Line3D(points, RgbColor(232, 121, 249), 0, 1.5, true));
		}

		// Point features (amenities, nodes, signs, stops, ...).
		foreach (PreviewPointFeature point in preview.PointFeatures)
		{
			var position = new V3(point.Position.X, 1.2 * upm, point.Position.Y);
			scene.Markers.Add(new Marker3D(position, PointFeatureColor(point.Layer, point.Kind), 0, 3));
			Include(position.X, position.Y, position.Z);
		}

		// Turn-restriction markers.
		foreach (PreviewRestriction restriction in preview.Restrictions)
		{
			var position = new V3(restriction.Position.X, 1.2 * upm, restriction.Position.Y);
			scene.Markers.Add(new Marker3D(position, RgbColor(239, 68, 68), 0, 3.2));
			Include(position.X, position.Y, position.Z);
		}

		// Shell outline, spawn, and light.
		PreviewShell shell = preview.Shell;
		double shellY = ground + 0.1 * upm;
		scene.ShellOuter =
		[
			new Way3D(ToRect(shell.OuterMinX, shell.OuterMinY, shell.OuterMaxX, shell.OuterMaxY, shellY)),
			new Way3D(ToRect(shell.InnerMinX, shell.InnerMinY, shell.InnerMaxX, shell.InnerMaxY, shellY))
		];
		if (shell.HasBuildings)
		{
			var spawn = new V3(shell.SpawnX, 1.5 * upm, shell.SpawnY);
			var light = new V3(shell.LightX, 2.5 * upm, shell.LightY);
			scene.Markers.Add(new Marker3D(spawn, RgbColor(74, 222, 128), 0, 5.5));
			scene.Markers.Add(new Marker3D(light, RgbColor(250, 204, 21), 0, 5.5));
			Include(spawn.X, spawn.Y, spawn.Z);
			Include(light.X, light.Y, light.Z);
		}

		if (!scene.HasBounds)
		{
			Include(shell.OuterMinX, 0, shell.OuterMinY);
			Include(shell.OuterMaxX, 0, shell.OuterMaxY);
		}

		scene.CenterX = (scene.MinX + scene.MaxX) * 0.5;
		scene.CenterY = (scene.MinY + scene.MaxY) * 0.5;
		scene.CenterZ = (scene.MinZ + scene.MaxZ) * 0.5;
		double halfX = (scene.MaxX - scene.MinX) * 0.5;
		double halfY = (scene.MaxY - scene.MinY) * 0.5;
		double halfZ = (scene.MaxZ - scene.MinZ) * 0.5;
		scene.Radius = Math.Sqrt(halfX * halfX + halfY * halfY + halfZ * halfZ);
		return scene;
	}

	private static V3[] ToWorld(IReadOnlyList<PreviewPoint> points, double height, Action<double, double, double> include)
	{
		var result = new V3[points.Count];
		for (int i = 0; i < points.Count; i++)
		{
			result[i] = new V3(points[i].X, height, points[i].Y);
			include(points[i].X, height, points[i].Y);
		}
		return result;
	}

	private static V3[] ToRect(double minX, double minY, double maxX, double maxY, double height) =>
	[
		new V3(minX, height, minY),
		new V3(maxX, height, minY),
		new V3(maxX, height, maxY),
		new V3(minX, height, maxY)
	];

	private static void AddGroundFace(Scene3D scene, IReadOnlyList<PreviewPoint> footprint, double height, Color color, Action<double, double, double> include)
	{
		if (footprint.Count < 3)
			return;
		var points = new V3[footprint.Count];
		for (int i = 0; i < footprint.Count; i++)
		{
			points[i] = new V3(footprint[i].X, height, footprint[i].Y);
			include(footprint[i].X, height, footprint[i].Y);
		}
		scene.GroundFaces.Add(new Face3D(points, new V3(0, 1, 0), color));
	}

	private static void AddSolidFace(Scene3D scene, V3[] points, V3 normal, Color color)
	{
		double cx = 0, cy = 0, cz = 0;
		foreach (V3 p in points)
		{
			cx += p.X;
			cy += p.Y;
			cz += p.Z;
		}
		double inv = 1.0 / points.Length;
		scene.SolidFaces.Add(new Face3D(points, normal, color, new V3(cx * inv, cy * inv, cz * inv)));
	}

	private static List<PreviewPoint> EnsureCounterClockwise(IReadOnlyList<PreviewPoint> ring)
	{
		double area = SignedArea(ring);
		if (area >= 0)
			return ring as List<PreviewPoint> ?? new List<PreviewPoint>(ring);
		var reversed = new List<PreviewPoint>(ring.Count);
		for (int i = ring.Count - 1; i >= 0; i--)
			reversed.Add(ring[i]);
		return reversed;
	}

	private static double SignedArea(IReadOnlyList<PreviewPoint> ring)
	{
		double area = 0;
		for (int i = 0; i < ring.Count; i++)
		{
			PreviewPoint a = ring[i];
			PreviewPoint b = ring[(i + 1) % ring.Count];
			area += a.X * b.Y - b.X * a.Y;
		}
		return area * 0.5;
	}

	private static Color LitColor(Color baseColor, double nx, double ny, double nz)
	{
		double length = Math.Sqrt(nx * nx + ny * ny + nz * nz);
		if (length > 1e-9)
		{
			nx /= length;
			ny /= length;
			nz /= length;
		}
		double diffuse = Math.Max(0, nx * LightX + ny * LightY + nz * LightZ);
		double factor = Math.Clamp(0.58 + 0.5 * diffuse, 0.45, 1.08);
		return Shade(baseColor, factor);
	}

	private static Color Shade(Color color, double factor) =>
		Color.FromArgb(
			color.A,
			(byte)Math.Clamp((int)Math.Round(color.R * factor), 0, 255),
			(byte)Math.Clamp((int)Math.Round(color.G * factor), 0, 255),
			(byte)Math.Clamp((int)Math.Round(color.B * factor), 0, 255));

	private static Color VegetationColor(VegetationType type) => type switch
	{
		VegetationType.Tree => RgbColor(52, 168, 83),
		VegetationType.Forest => RgbColor(47, 122, 59),
		VegetationType.Wood => RgbColor(53, 107, 58),
		VegetationType.Grass => RgbColor(123, 201, 111),
		VegetationType.Meadow => RgbColor(163, 217, 119),
		VegetationType.Scrub => RgbColor(111, 175, 90),
		VegetationType.Heath => RgbColor(181, 139, 90),
		_ => RgbColor(60, 140, 60)
	};

	private static Color LanduseColor(string? landuse)
	{
		string key = (landuse ?? string.Empty).Trim().ToLowerInvariant();
		return key switch
		{
			"residential" => RgbColor(107, 114, 128),
			"commercial" or "retail" => RgbColor(124, 111, 100),
			"industrial" => RgbColor(107, 91, 115),
			"farmland" or "farmyard" => RgbColor(138, 154, 91),
			"orchard" or "vineyard" => RgbColor(110, 140, 58),
			"forest" => RgbColor(47, 107, 58),
			"grass" or "meadow" or "park" => RgbColor(78, 140, 87),
			"cemetery" => RgbColor(79, 122, 99),
			"recreation_ground" => RgbColor(78, 140, 106),
			"quarry" => RgbColor(140, 122, 107),
			"construction" => RgbColor(154, 123, 79),
			_ => LanduseFallbackPalette[Math.Abs((key.GetHashCode() & 0x7FFFFFFF) % LanduseFallbackPalette.Length)]
		};
	}

	private static Color RouteColor(string? routeType)
	{
		string key = (routeType ?? string.Empty).Trim().ToLowerInvariant();
		if (key.Contains("tram")) return RgbColor(239, 68, 68);
		if (key.Contains("subway") || key.Contains("metro")) return RgbColor(167, 139, 250);
		if (key.Contains("rail") || key.Contains("train")) return RgbColor(96, 165, 250);
		if (key.Contains("ferry")) return RgbColor(56, 189, 248);
		if (key.Contains("bus") || key.Contains("trolley")) return RgbColor(249, 115, 22);
		return RgbColor(251, 113, 133);
	}

	private static Color PointFeatureColor(OsmLayer layer, OsmPointKind kind)
	{
		if (kind == OsmPointKind.RestrictionSign)
			return RgbColor(239, 68, 68);
		if (kind == OsmPointKind.TrafficSignals)
			return RgbColor(248, 113, 113);
		return layer switch
		{
			OsmLayer.Amenities => RgbColor(245, 158, 11),
			OsmLayer.Nodes => RgbColor(163, 230, 53),
			OsmLayer.Addresses => RgbColor(251, 146, 60),
			_ => RgbColor(251, 146, 60)
		};
	}

	private static Color RgbColor(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
	private static Color RgbColor(double r, double g, double b) => Color.FromRgb((byte)Math.Clamp(r, 0, 255), (byte)Math.Clamp(g, 0, 255), (byte)Math.Clamp(b, 0, 255));
	private static IBrush Rgb(byte r, byte g, byte b) => new SolidColorBrush(Color.FromRgb(r, g, b));

	private enum DragMode { None, Rotate, Pan }

	// ---- Scene data ---------------------------------------------------------------------

	private readonly record struct V3(double X, double Y, double Z);

	private sealed class Face3D
	{
		public Face3D(V3[] points, V3 normal, Color fill, V3? centroid = null)
		{
			Points = points;
			Normal = normal;
			Fill = fill;
			if (centroid is V3 c)
			{
				Centroid = c;
			}
			else
			{
				double x = 0, y = 0, z = 0;
				foreach (V3 p in points)
				{
					x += p.X;
					y += p.Y;
					z += p.Z;
				}
				double inv = 1.0 / points.Length;
				Centroid = new V3(x * inv, y * inv, z * inv);
			}
		}

		public V3[] Points { get; }
		public V3 Normal { get; }
		public Color Fill { get; }
		public V3 Centroid { get; }
	}

	private sealed record Line3D(V3[] Points, Color Color, double WidthUnits, double FixedPixels, bool Dashed);

	private sealed record Marker3D(V3 Position, Color Color, double RadiusUnits, double RadiusPixels);

	private sealed record Way3D(V3[] Points);

	private readonly record struct ProjectedFace(double Depth, Point[] Points, Color Fill);

	private sealed class Scene3D
	{
		public List<Face3D> GroundFaces { get; } = new();
		public List<Line3D> GroundLines { get; } = new();
		public List<Face3D> SolidFaces { get; } = new();
		public List<Line3D> ElevatedLines { get; } = new();
		public List<Marker3D> Markers { get; } = new();
		public Way3D[] ShellOuter { get; set; } = Array.Empty<Way3D>();
		public bool HasBounds;
		public double MinX, MaxX, MinY, MaxY, MinZ, MaxZ;
		public double CenterX, CenterY, CenterZ, Radius;
	}
}
