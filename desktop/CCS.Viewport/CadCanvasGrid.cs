using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CCS.Viewport;

public sealed class CadCanvasGrid : FrameworkElement
{
    private static readonly Pen Minor = MakePen(Color.FromRgb(45, 54, 64), 1);
    private static readonly Pen Major = MakePen(Color.FromRgb(65, 78, 90), 1);
    private static readonly Typeface AxisFont = new("Segoe UI");
    private static readonly (Vector3D Direction, string Label, Pen Stroke)[] Axes =
    [
        (new Vector3D(1, 0, 0), "X", MakePen(Color.FromRgb(245, 95, 95), 2)),
        (new Vector3D(0, 1, 0), "Y", MakePen(Color.FromRgb(105, 215, 130), 2)),
        (new Vector3D(0, 0, 1), "Z", MakePen(Color.FromRgb(105, 165, 255), 2))
    ];

    private Point3D target;
    private Vector3D right = new(1, 0, 0);
    private Vector3D up = new(0, 1, 0);
    private double cameraWidth = 1000;
    private bool showGrid = true;

    public void SetView(Point3D center, Vector3D horizontal, Vector3D vertical, double width, bool grid)
    {
        target = center;
        right = horizontal;
        up = vertical;
        cameraWidth = width;
        showGrid = grid;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        base.OnRender(drawing);
        if (ActualWidth <= 0 || ActualHeight <= 0 || cameraWidth <= 0) return;

        if (showGrid && Math.Abs(Vector3D.CrossProduct(right, up).Z) > 0.01)
        {
            var scale = ActualWidth / cameraWidth;
            var spacing = Math.Pow(10, Math.Floor(Math.Log10(55 / scale)));
            if (spacing * scale < 20) spacing *= 5;
            var extent = cameraWidth * Math.Max(1, ActualHeight / ActualWidth) * 2;
            var x = Math.Round(target.X / spacing) * spacing;
            var y = Math.Round(target.Y / spacing) * spacing;
            var steps = (int)Math.Min(80, Math.Ceiling(extent / spacing));
            Point Project(double px, double py)
            {
                var offset = new Point3D(px, py, 0) - target;
                return new Point(ActualWidth / 2 + Vector3D.DotProduct(offset, right) * scale,
                    ActualHeight / 2 - Vector3D.DotProduct(offset, up) * scale);
            }

            for (int i = -steps; i <= steps; i++)
            {
                var gx = x + i * spacing;
                var gy = y + i * spacing;
                drawing.DrawLine(GridPen(gx, spacing), Project(gx, y - extent), Project(gx, y + extent));
                drawing.DrawLine(GridPen(gy, spacing), Project(x - extent, gy), Project(x + extent, gy));
            }
        }

        var origin = new Point(ActualWidth - 60, ActualHeight - 55);
        foreach (var (direction, label, stroke) in Axes)
        {
            var tilt = new Vector(Vector3D.DotProduct(direction, right), -Vector3D.DotProduct(direction, up));
            var tip = origin + tilt * 30;
            if (tilt.LengthSquared < 0.004)
                drawing.DrawEllipse(null, stroke, origin, 3, 3);
            else
                drawing.DrawLine(stroke, origin, tip);
            var text = new FormattedText(label, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                AxisFont, 12, stroke.Brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawing.DrawText(text, tip + new Vector(4, -7));
        }
    }

    private static Pen GridPen(double coordinate, double spacing) =>
        Math.Abs(coordinate / spacing % 5) < 0.001 ? Major : Minor;

    private static Pen MakePen(Color color, double width)
    {
        var pen = new Pen(new SolidColorBrush(color), width);
        pen.Freeze();
        return pen;
    }
}
