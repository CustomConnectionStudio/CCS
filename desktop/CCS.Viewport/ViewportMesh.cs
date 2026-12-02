using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using CCS.Geometry;

namespace CCS.Viewport;

public static class ViewportMesh
{
    private static readonly ConditionalWeakTable<MeshData, MeshGeometry3D> Cache = new();

    public static MeshGeometry3D From(MeshData data) => Cache.GetValue(data, static source =>
    {
        var mesh = new MeshGeometry3D
        {
            Positions = new Point3DCollection(source.Positions.Select(point => new Point3D(point.X, point.Y, point.Z))),
            TriangleIndices = new Int32Collection(source.TriangleIndices)
        };
        mesh.Freeze();
        return mesh;
    });
}
