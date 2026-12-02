using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CCS.Viewport;

public sealed class OrientationCube : FrameworkElement
{
    private sealed record Face(string Label, Vector3D Normal, Vector3D Across, Vector3D Along, Brush Fill);
    private sealed record FaceHit(Face Face, Point[] Points, Vector3D[] Corners);
    private static readonly Face[] Faces =
    [
        new("RIGHT", new(1, 0, 0), new(0, 1, 0), new(0, 0, 1), ColorBrush(59, 104, 139)),
        new("LEFT", new(-1, 0, 0), new(0, 1, 0), new(0, 0, 1), ColorBrush(59, 104, 139)),
        new("BACK", new(0, 1, 0), new(1, 0, 0), new(0, 0, 1), ColorBrush(48, 79, 106)),
        new("FRONT", new(0, -1, 0), new(1, 0, 0), new(0, 0, 1), ColorBrush(48, 79, 106)),
        new("TOP", new(0, 0, 1), new(1, 0, 0), new(0, 1, 0), ColorBrush(79, 122, 147)),
        new("BOTTOM", new(0, 0, -1), new(1, 0, 0), new(0, 1, 0), ColorBrush(79, 122, 147))
    ];
    private static readonly Brush Accent = ColorBrush(255, 190, 88);
    private static readonly Pen Border = MakePen(ColorBrush(154, 180, 197), 1);
    private static readonly Pen Highlight = MakePen(Accent, 2);
    private static readonly Typeface LabelFont = new("Segoe UI");

    private readonly List<FaceHit> hits = [];
    private Vector3D outward = new(1, 0, 0);
    private Vector3D right = new(0, 1, 0);
    private Vector3D up = new(0, 0, 1);
    private Vector3D? hovered;
    private Point? pressStart;
    private Point? dragPosition;

    public event EventHandler<Vector3D>? ViewRequested;
    public event EventHandler<Vector>? OrbitRequested;

    public void SetOrientation(Vector3D camera, Vector3D horizontal, Vector3D vertical)
    {
        outward = camera;
        right = horizontal;
        up = vertical;
        hovered = null;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        hits.Clear();
        drawing.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        foreach (var face in Faces.Where(face => Vector3D.DotProduct(face.Normal, outward) > 0.001))
        {
            Vector3D[] corners =
            [
                face.Normal - face.Across - face.Along,
                face.Normal + face.Across - face.Along,
                face.Normal + face.Across + face.Along,
                face.Normal - face.Across + face.Along
            ];
            var points = corners.Select(Project).ToArray();
            hits.Add(new FaceHit(face, points, corners));
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                path.BeginFigure(points[0], true, true);
                path.PolyLineTo(points[1..], true, false);
            }
            geometry.Freeze();
            drawing.DrawGeometry(face.Fill, hovered == face.Normal ? Highlight : Border, geometry);
            if (Vector3D.DotProduct(face.Normal, outward) < 0.37) continue;
            var text = new FormattedText(face.Label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                LabelFont, 8.5, Brushes.White, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            var center = Project(face.Normal);
            drawing.DrawText(text, new Point(center.X - text.Width / 2, center.Y - text.Height / 2));
        }

        if (hovered is { } direction && direction.LengthSquared > 1)
        {
            if (direction.LengthSquared > 2)
            {
                drawing.DrawEllipse(Accent, null, Project(direction), 3.5, 3.5);
            }
            else
            {
                var edgeAxis = direction.X == 0 ? new Vector3D(1, 0, 0) :
                    direction.Y == 0 ? new Vector3D(0, 1, 0) : new Vector3D(0, 0, 1);
                drawing.DrawLine(Highlight, Project(direction - edgeAxis), Project(direction + edgeAxis));
            }
        }
    }

    protected override HitTestResult HitTestCore(PointHitTestParameters parameters) =>
        Hit(parameters.HitPoint) != null ? new PointHitTestResult(this, parameters.HitPoint) : null!;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var position = e.GetPosition(this);
        if (pressStart is { } start)
        {
            if (dragPosition.HasValue || (position - start).Length >= 4)
            {
                var delta = position - (dragPosition ?? start);
                dragPosition = position;
                Cursor = Cursors.SizeAll;
                OrbitRequested?.Invoke(this, delta);
            }
            e.Handled = true;
            return;
        }

        var direction = Hit(position);
        if (hovered == direction) return;
        hovered = direction;
        Cursor = direction.HasValue ? Cursors.Hand : Cursors.Arrow;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        hovered = null;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        var position = e.GetPosition(this);
        if (Hit(position) == null || !CaptureMouse()) return;
        pressStart = position;
        dragPosition = null;
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (pressStart == null) return;
        var direction = dragPosition == null ? Hit(e.GetPosition(this)) : null;
        ReleaseMouseCapture();
        if (direction is { } view) ViewRequested?.Invoke(this, view);
        e.Handled = true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        pressStart = null;
        dragPosition = null;
        Cursor = Cursors.Arrow;
    }

    private Point Project(Vector3D world)
    {
        var halfSide = Math.Min(ActualWidth, ActualHeight) * 0.25;
        return new Point(ActualWidth / 2 + Vector3D.DotProduct(world, right) * halfSide,
            ActualHeight / 2 - Vector3D.DotProduct(world, up) * halfSide);
    }

    private Vector3D? Hit(Point mouse)
    {
        Vector3D? result = null;
        double closest = 5 * 5;
        foreach (var hit in hits)
        {
            for (int i = 0; i < hit.Points.Length; i++)
            {
                var distance = (hit.Points[i] - mouse).LengthSquared;
                if (distance >= closest) continue;
                closest = distance;
                result = hit.Corners[i];
            }
        }
        if (result.HasValue) return result;

        closest = 3 * 3;
        foreach (var hit in hits)
        {
            for (int i = 0; i < hit.Points.Length; i++)
            {
                int next = (i + 1) % hit.Points.Length;
                var edge = hit.Points[next] - hit.Points[i];
                if (edge.LengthSquared < 1) continue;
                var fraction = Math.Clamp(Vector.Multiply(mouse - hit.Points[i], edge) / edge.LengthSquared, 0, 1);
                var distance = (hit.Points[i] + edge * fraction - mouse).LengthSquared;
                if (distance >= closest) continue;
                closest = distance;
                result = (hit.Corners[i] + hit.Corners[next]) * 0.5;
            }
        }
        if (result.HasValue) return result;

        foreach (var hit in hits)
        {
            int sign = 0;
            bool inside = true;
            for (int i = 0; i < hit.Points.Length; i++)
            {
                var start = hit.Points[i];
                var end = hit.Points[(i + 1) % hit.Points.Length];
                int cross = Math.Sign(Vector.CrossProduct(end - start, mouse - start));
                if (cross == 0) continue;
                if (sign != 0 && sign != cross) { inside = false; break; }
                sign = cross;
            }
            if (inside) return hit.Face.Normal;
        }
        return null;
    }

    private static SolidColorBrush ColorBrush(byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromRgb(red, green, blue));
        brush.Freeze();
        return brush;
    }

    private static Pen MakePen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }
}
