using System.Windows;
using System.Windows.Media.Media3D;

namespace CCS.Viewport;

public sealed class ProjectedMeshSelection
{
    private readonly Point3D eye;
    private readonly Vector3D right;
    private readonly Vector3D up;
    private readonly Vector3D forward;
    private readonly double scale;
    private readonly Point center;

    public ProjectedMeshSelection(OrthographicCamera camera, Size viewport)
    {
        eye = camera.Position;
        up = camera.UpDirection;
        up.Normalize();
        right = Vector3D.CrossProduct(camera.LookDirection, up);
        right.Normalize();
        forward = camera.LookDirection;
        forward.Normalize();
        scale = viewport.Width / camera.Width;
        center = new Point(viewport.Width / 2, viewport.Height / 2);
    }

    public bool Matches(MeshGeometry3D mesh, Rect area, bool crossing)
    {
        var projectedBounds = ProjectBounds(mesh.Bounds);
        if (projectedBounds.IsEmpty) return false;
        if (!area.IntersectsWith(projectedBounds)) return false;
        if (area.Contains(projectedBounds)) return true;
        if (!crossing) return mesh.Positions.All(point => area.Contains(Project(point)));

        var positions = mesh.Positions.Select(Project).ToArray();
        var indices = mesh.TriangleIndices;
        for (int i = 0; i + 2 < indices.Count; i += 3)
        {
            if (Intersects(area, positions[indices[i]], positions[indices[i + 1]], positions[indices[i + 2]]))
                return true;
        }
        return false;
    }

    public bool Matches(MeshGeometry3D mesh, ViewportLasso lasso)
    {
        var bounds = ProjectBounds(mesh.Bounds);
        if (bounds.IsEmpty || !lasso.Bounds.IntersectsWith(bounds)) return false;
        if (lasso.Contains(bounds)) return true;

        var positions = mesh.Positions.Select(Project).ToArray();
        var indices = mesh.TriangleIndices;
        if (indices.Count == 0) return false;
        var window = lasso.Mode == LassoMode.Window;
        for (int i = 0; i + 2 < indices.Count; i += 3)
        {
            bool hit = lasso.Matches(positions[indices[i]], positions[indices[i + 1]], positions[indices[i + 2]]);
            if (hit != window) return hit;
        }
        return window;
    }

    public double? PickDistance(MeshGeometry3D mesh, Point point)
    {
        if (!ProjectBounds(mesh.Bounds).Contains(point)) return null;
        var positions = mesh.Positions;
        var indices = mesh.TriangleIndices;
        var projected = positions.Select(Project).ToArray();
        double nearest = double.PositiveInfinity;

        for (int i = 0; i + 2 < indices.Count; i += 3)
        {
            var ia = indices[i];
            var ib = indices[i + 1];
            var ic = indices[i + 2];
            var a = projected[ia];
            var ab = projected[ib] - a;
            var ac = projected[ic] - a;
            var offset = point - a;
            var divisor = Vector.CrossProduct(ab, ac);
            if (Math.Abs(divisor) < 1e-9) continue;

            var u = Vector.CrossProduct(offset, ac) / divisor;
            var v = Vector.CrossProduct(ab, offset) / divisor;
            if (u < 0 || v < 0 || u + v > 1) continue;
            var intersection = positions[ia] + u * (positions[ib] - positions[ia]) + v * (positions[ic] - positions[ia]);
            var depth = Vector3D.DotProduct(intersection - eye, forward);
            if (depth >= 0 && depth < nearest) nearest = depth;
        }

        return double.IsFinite(nearest) ? nearest : null;
    }

    private Rect ProjectBounds(Rect3D bounds)
    {
        if (bounds.IsEmpty) return Rect.Empty;
        var projected = Rect.Empty;
        foreach (double x in new[] { bounds.X, bounds.X + bounds.SizeX })
            foreach (double y in new[] { bounds.Y, bounds.Y + bounds.SizeY })
                foreach (double z in new[] { bounds.Z, bounds.Z + bounds.SizeZ })
                    projected.Union(Project(new Point3D(x, y, z)));
        return projected;
    }

    private Point Project(Point3D position)
    {
        var offset = position - eye;
        return new Point(center.X + Vector3D.DotProduct(offset, right) * scale,
            center.Y - Vector3D.DotProduct(offset, up) * scale);
    }

    private static bool Intersects(Rect area, Point a, Point b, Point c)
    {
        var bounds = new Rect(a, b);
        bounds.Union(c);
        if (!area.IntersectsWith(bounds)) return false;
        var center = new Point(area.X + area.Width / 2, area.Y + area.Height / 2);
        return Overlaps(b - a) && Overlaps(c - b) && Overlaps(a - c);

        bool Overlaps(Vector edge)
        {
            var axis = new Vector(-edge.Y, edge.X);
            var radius = area.Width / 2 * Math.Abs(axis.X) + area.Height / 2 * Math.Abs(axis.Y);
            double pa = Vector.Multiply(a - center, axis);
            double pb = Vector.Multiply(b - center, axis);
            double pc = Vector.Multiply(c - center, axis);
            return Math.Min(pa, Math.Min(pb, pc)) <= radius && Math.Max(pa, Math.Max(pb, pc)) >= -radius;
        }
    }
}
