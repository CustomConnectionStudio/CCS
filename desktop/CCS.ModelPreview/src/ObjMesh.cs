using System.Globalization;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CCS;

internal sealed record ObjMesh(MeshGeometry3D Mesh, int ObjectCount)
{
    public static ObjMesh Read(string path, CancellationToken cancellation)
    {
        var positions = new Point3DCollection();
        var indices = new Int32Collection();
        var objects = 0;
        foreach (var line in File.ReadLines(path))
        {
            cancellation.ThrowIfCancellationRequested();
            var comment = line.IndexOf('#');
            var tokens = (comment < 0 ? line : line[..comment])
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0) continue;

            switch (tokens[0])
            {
                case "o":
                    objects++;
                    break;
                case "v":
                    if (tokens.Length < 4 || positions.Count >= 2_000_000)
                        throw new InvalidDataException("Invalid OBJ vertex or preview vertex limit exceeded.");
                    positions.Add(new Point3D(Coordinate(tokens[1]), Coordinate(tokens[2]), Coordinate(tokens[3])));
                    break;
                case "f":
                    if (tokens.Length < 4 || indices.Count + 3L * (tokens.Length - 3) > 6_000_000)
                        throw new InvalidDataException("Invalid OBJ face or preview triangle limit exceeded.");
                    var first = Index(tokens[1], positions.Count);
                    var previous = Index(tokens[2], positions.Count);
                    for (var i = 3; i < tokens.Length; i++)
                    {
                        var next = Index(tokens[i], positions.Count);
                        indices.Add(first);
                        indices.Add(previous);
                        indices.Add(next);
                        previous = next;
                    }
                    break;
            }
        }
        if (indices.Count == 0) throw new InvalidDataException("SolidCraft returned no drawable triangles.");
        var mesh = new MeshGeometry3D { Positions = positions, TriangleIndices = indices };
        mesh.Freeze();
        return new ObjMesh(mesh, objects);
    }

    private static double Coordinate(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
            ? value : throw new InvalidDataException("Invalid OBJ coordinate.");

    private static int Index(string token, int count)
    {
        var raw = int.Parse(token.Split('/')[0], CultureInfo.InvariantCulture);
        var index = raw < 0 ? count + raw : raw - 1;
        return index >= 0 && index < count ? index : throw new InvalidDataException("OBJ index is out of range.");
    }
}
