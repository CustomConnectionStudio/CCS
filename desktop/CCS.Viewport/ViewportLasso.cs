using System.Windows;
using System.Windows.Media;
using MediaGeometry = System.Windows.Media.Geometry;

namespace CCS.Viewport;

public enum LassoMode { Window, Crossing, Fence }

public sealed class ViewportLasso
{
    private readonly Point[] points;

    public ViewportLasso(IEnumerable<Point> path, LassoMode mode)
    {
        points = path.ToArray();
        Mode = mode;
        Outline = CreatePath(points, mode != LassoMode.Fence);
        var bounds = Rect.Empty;
        foreach (var point in points) bounds.Union(point);
        Bounds = bounds;
    }

    public LassoMode Mode { get; }
    public MediaGeometry Outline { get; }
    internal Rect Bounds { get; }

    internal bool Contains(Rect rectangle) =>
        Mode != LassoMode.Fence && Bounds.Contains(rectangle) &&
        Outline.FillContainsWithDetail(new RectangleGeometry(rectangle)) == IntersectionDetail.FullyContains;

    internal bool Matches(Point a, Point b, Point c)
    {
        var box = new Rect(a, b);
        box.Union(c);
        if (!Bounds.IntersectsWith(box)) return false;

        if (Mode == LassoMode.Fence)
        {
            for (int i = 1; i < points.Length; i++)
            {
                var first = points[i - 1];
                var second = points[i];
                if (InTriangle(first, a, b, c) || InTriangle(second, a, b, c) ||
                    Crosses(first, second, a, b) || Crosses(first, second, b, c) || Crosses(first, second, c, a))
                    return true;
            }
            return false;
        }

        if (Mode == LassoMode.Window && (!Outline.FillContains(a) || !Outline.FillContains(b) || !Outline.FillContains(c)))
            return false;
        if (Mode == LassoMode.Crossing && (Outline.FillContains(a) || Outline.FillContains(b) || Outline.FillContains(c)))
            return true;

        var triangle = CreatePath([a, b, c], true);
        MediaGeometry projected = Math.Abs(Vector.CrossProduct(b - a, c - a)) < 1e-7
            ? triangle.GetWidenedPathGeometry(new Pen(Brushes.Black, 0.1))
            : triangle;
        var detail = Outline.FillContainsWithDetail(projected);
        return Mode == LassoMode.Window ? detail == IntersectionDetail.FullyContains : detail != IntersectionDetail.Empty;
    }

    private static StreamGeometry CreatePath(Point[] vertices, bool closed)
    {
        var geometry = new StreamGeometry { FillRule = FillRule.EvenOdd };
        if (vertices.Length > 0)
        {
            using var context = geometry.Open();
            context.BeginFigure(vertices[0], closed, closed);
            if (vertices.Length > 1) context.PolyLineTo(vertices[1..], true, false);
        }
        geometry.Freeze();
        return geometry;
    }

    private static bool InTriangle(Point point, Point a, Point b, Point c)
    {
        double area = Vector.CrossProduct(b - a, c - a);
        if (Math.Abs(area) < 1e-7) return false;
        double ab = Vector.CrossProduct(b - a, point - a) * area;
        double bc = Vector.CrossProduct(c - b, point - b) * area;
        double ca = Vector.CrossProduct(a - c, point - c) * area;
        return ab >= 0 && bc >= 0 && ca >= 0;
    }

    private static bool Crosses(Point a, Point b, Point c, Point d)
    {
        if (!new Rect(a, b).IntersectsWith(new Rect(c, d))) return false;
        double abc = Vector.CrossProduct(b - a, c - a);
        double abd = Vector.CrossProduct(b - a, d - a);
        double cda = Vector.CrossProduct(d - c, a - c);
        double cdb = Vector.CrossProduct(d - c, b - c);
        return abc * abd <= 0 && cda * cdb <= 0;
    }
}
