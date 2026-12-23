using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Osm2ValveMaps.Core;

namespace Osm2ValveMaps.Gui.Controls;

/// <summary>Lightweight axonometric extrusion preview for projected building footprints.</summary>
public sealed class Building3DPreviewControl : Control
{
	private const double ZoomBase = 1.15;
	private static readonly IBrush Background = new SolidColorBrush(Color.FromRgb(13, 20, 28));
	private static readonly IBrush RoofBrush = new SolidColorBrush(Color.FromRgb(63, 145, 177));
	private static readonly IBrush WallBrush = new SolidColorBrush(Color.FromRgb(35, 83, 112));
	private static readonly IBrush SideBrush = new SolidColorBrush(Color.FromRgb(25, 61, 86));
	private static readonly IPen Outline = new Pen(new SolidColorBrush(Color.FromRgb(125, 190, 210)), 1);

	public static readonly StyledProperty<ConversionPreview?> PreviewProperty =
		AvaloniaProperty.Register<Building3DPreviewControl, ConversionPreview?>(nameof(Preview));

	public ConversionPreview? Preview
	{
		get => GetValue(PreviewProperty);
		set => SetValue(PreviewProperty, value);
	}

	private double _zoom = 1;
	private bool _dragging;
	private Point _lastPointer;
	private Vector _pan;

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
			_zoom = 1;
			_pan = default;
			_dragging = false;
			InvalidateVisual();
		}
	}
	public override void Render(DrawingContext context)
	{
		base.Render(context);
		Size size = Bounds.Size;
		context.DrawRectangle(Background, null, new Rect(size));
		ConversionPreview? preview = Preview;
		if (preview is null || preview.Buildings.Count == 0 || size.Width < 4 || size.Height < 4)
			return;

		double[] xs = preview.Buildings.SelectMany(b => b.Parts).SelectMany(p => p).Select(p => p.X).ToArray();
		double[] ys = preview.Buildings.SelectMany(b => b.Parts).SelectMany(p => p).Select(p => p.Y).ToArray();
		if (xs.Length == 0 || ys.Length == 0)
			return;
		double minX = xs.Min();
		double maxX = xs.Max();
		double minY = ys.Min();
		double maxY = ys.Max();
		double minH = preview.Buildings.Min(b => b.BottomUnits);
		double maxH = preview.Buildings.Max(b => b.TopUnits);
		double spanX = maxX - minX;
		double spanY = maxY - minY;
		double spanH = maxH - minH;
		double projectedWidth = Math.Max((spanX + spanY) * 0.72, 1);
		double projectedHeight = Math.Max((spanX + spanY) * 0.36 + spanH * 0.82, 1);
		double scale = Math.Min((size.Width - 40) / projectedWidth, (size.Height - 40) / projectedHeight) * _zoom;
		if (!double.IsFinite(scale) || scale <= 0)
			return;
		double cx = (minX + maxX) * 0.5;
		double cy = (minY + maxY) * 0.5;
		Point Project(double x, double y, double z) => new(
			size.Width * 0.5 + _pan.X + ((x - cx) - (y - cy)) * 0.72 * scale,
			size.Height * 0.5 + _pan.Y + ((x - cx) + (y - cy)) * 0.36 * scale - ((z - minH) - spanH * 0.5) * 0.82 * scale);

		foreach (PreviewBuilding building in preview.Buildings)
		{
			foreach (IReadOnlyList<PreviewPoint> part in building.Parts)
			{
				if (part.Count < 3)
					continue;
				double winding = 0;
				for (int i = 0; i < part.Count; i++)
				{
					PreviewPoint a = part[i];
					PreviewPoint b = part[(i + 1) % part.Count];
					winding += a.X * b.Y - b.X * a.Y;
				}
				if (Math.Abs(winding) < 1e-9)
					continue;
				var bottom = part.Select(p => Project(p.X, p.Y, building.BottomUnits)).ToArray();
				var top = part.Select(p => Project(p.X, p.Y, building.TopUnits)).ToArray();
				DrawPolygon(context, top, RoofBrush);
				for (int i = 0; i < part.Count; i++)
				{
					int j = (i + 1) % part.Count;
					PreviewPoint a = part[i];
					PreviewPoint b = part[j];
					double dx = b.X - a.X;
					double dy = b.Y - a.Y;
					bool cameraFacing = winding >= 0 ? dx - dy > 1e-9 : dx - dy < -1e-9;
					if (!cameraFacing)
						continue;
					DrawPolygon(context, [bottom[i], bottom[j], top[j], top[i]], Math.Abs(dx + dy) > 1e-9 ? WallBrush : SideBrush);
				}
			}
		}
	}

	private static void DrawPolygon(DrawingContext context, IReadOnlyList<Point> points, IBrush brush)
	{
		if (points.Count < 3)
			return;
		var geometry = new StreamGeometry();
		using (StreamGeometryContext g = geometry.Open())
		{
			g.BeginFigure(points[0], true);
			for (int i = 1; i < points.Count; i++)
				g.LineTo(points[i]);
			g.EndFigure(true);
		}
		context.DrawGeometry(brush, Outline, geometry);
	}

	protected override void OnPointerPressed(Avalonia.Input.PointerPressedEventArgs e)
	{
		base.OnPointerPressed(e);
		if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
		{
			_dragging = true;
			_lastPointer = e.GetPosition(this);
			e.Pointer.Capture(this);
		}
	}

	protected override void OnPointerMoved(Avalonia.Input.PointerEventArgs e)
	{
		base.OnPointerMoved(e);
		if (!_dragging)
			return;
		Point current = e.GetPosition(this);
		_pan += current - _lastPointer;
		_lastPointer = current;
		InvalidateVisual();
	}

	protected override void OnPointerReleased(Avalonia.Input.PointerReleasedEventArgs e)
	{
		base.OnPointerReleased(e);
		_dragging = false;
		e.Pointer.Capture(null);
	}

	protected override void OnPointerCaptureLost(Avalonia.Input.PointerCaptureLostEventArgs e)
	{
		base.OnPointerCaptureLost(e);
		_dragging = false;
	}

	protected override void OnPointerWheelChanged(Avalonia.Input.PointerWheelEventArgs e)
	{
		base.OnPointerWheelChanged(e);
		_zoom = Math.Clamp(_zoom * Math.Pow(ZoomBase, e.Delta.Y), 0.02, 100);
		InvalidateVisual();
		e.Handled = true;
	}
}
