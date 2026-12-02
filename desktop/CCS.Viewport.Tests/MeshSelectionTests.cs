using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Xunit;

namespace CCS.Viewport.Tests;

public sealed class MeshSelectionTests
{
    [Fact]
    public void WindowRequiresTheWholeMeshAndCrossingUsesTriangles()
    {
        var selection = CreateSelection();
        var mesh = Triangle(0);

        Assert.True(selection.Matches(mesh, new Rect(48, 28, 25, 24), crossing: false));
        Assert.False(selection.Matches(mesh, new Rect(53, 41, 4, 4), crossing: false));
        Assert.True(selection.Matches(mesh, new Rect(53, 41, 4, 4), crossing: true));
        Assert.False(selection.Matches(mesh, new Rect(67, 30, 2, 2), crossing: true));
    }

    [Fact]
    public void ClickTestsTriangleCoverageAndReturnsDepth()
    {
        var selection = CreateSelection();
        var hit = new Point(55, 45);

        Assert.Equal<double?>(20d, selection.PickDistance(Triangle(0), hit));
        Assert.Equal<double?>(10d, selection.PickDistance(Triangle(10), hit));
        Assert.Null(selection.PickDistance(Triangle(0), new Point(68, 32)));
    }

    [Fact]
    public void ConcaveLassoTestsTriangleCoverageAndFenceIsOpen()
    {
        var selection = CreateSelection();
        var mesh = Triangle(0);
        Point[] concave =
        [
            new(47, 26), new(73, 26), new(73, 54), new(59, 54),
            new(59, 42), new(54, 42), new(54, 54), new(47, 54)
        ];

        Assert.False(selection.Matches(mesh, new ViewportLasso(concave, LassoMode.Window)));
        Assert.True(selection.Matches(mesh, new ViewportLasso(concave, LassoMode.Crossing)));
        Assert.True(selection.Matches(mesh, new ViewportLasso([new(45, 43), new(75, 43)], LassoMode.Fence)));
        Assert.False(selection.Matches(mesh,
            new ViewportLasso([new(45, 43), new(45, 25), new(75, 25), new(75, 43)], LassoMode.Fence)));
    }

    [Fact]
    public void LassoRejectsObjectsInsideItsBoundsButOutsideTheShape()
    {
        var selection = CreateSelection();
        Point[] path = [new(72, 38), new(60, 28), new(72, 28)];
        Assert.False(selection.Matches(Triangle(0), new ViewportLasso(path, LassoMode.Crossing)));
    }

    private static ProjectedMeshSelection CreateSelection() => new(new OrthographicCamera
    {
        Position = new Point3D(0, 0, 20),
        LookDirection = new Vector3D(0, 0, -1),
        UpDirection = new Vector3D(0, 1, 0),
        Width = 100
    }, new Size(100, 100));

    private static MeshGeometry3D Triangle(double z) => new()
    {
        Positions = new Point3DCollection { new(0, 0, z), new(20, 0, z), new(0, 20, z) },
        TriangleIndices = new Int32Collection { 0, 1, 2 }
    };
}
