namespace CCS.Geometry;

public readonly record struct MeshPoint(double X, double Y, double Z);

public sealed class MeshData(IEnumerable<MeshPoint> positions, IEnumerable<int> triangleIndices)
{
    public IReadOnlyList<MeshPoint> Positions { get; } = Array.AsReadOnly(positions.ToArray());
    public IReadOnlyList<int> TriangleIndices { get; } = Array.AsReadOnly(triangleIndices.ToArray());
}
