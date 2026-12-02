using System.Globalization;
using System.IO;
using CCS.Geometry;

namespace CCS.ThreeD;

public sealed record ObjMeshGroup(string Name, MeshData Mesh);

public sealed record ObjMesh(IReadOnlyList<ObjMeshGroup> Groups)
{
    public static ObjMesh Read(string path, CancellationToken cancellation)
    {
        var positions = new List<MeshPoint>();
        var indices = new List<int>();
        var groups = new List<ObjMeshGroup>();
        string name = "Mesh";
        bool hasObjectNames = false;
        int indexCount = 0;

        void FinishGroup()
        {
            if (indices.Count == 0) return;
            var localPositions = new List<MeshPoint>();
            var localIndices = new List<int>(indices.Count);
            var remap = new Dictionary<int, int>();
            foreach (int originalIndex in indices)
            {
                cancellation.ThrowIfCancellationRequested();
                if (!remap.TryGetValue(originalIndex, out var localIndex))
                {
                    localIndex = localPositions.Count;
                    remap.Add(originalIndex, localIndex);
                    localPositions.Add(positions[originalIndex]);
                }
                localIndices.Add(localIndex);
            }
            groups.Add(new ObjMeshGroup(name, new MeshData(localPositions, localIndices)));
            indices.Clear();
        }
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
                    hasObjectNames = true;
                    goto case "g";
                case "g":
                    if (tokens[0] == "g" && hasObjectNames) break;
                    FinishGroup();
                    name = tokens.Length > 1 ? string.Join(" ", tokens.Skip(1)) : "Mesh";
                    break;
                case "v":
                    if (tokens.Length < 4 || positions.Count >= 2_000_000)
                        throw new InvalidDataException("Invalid OBJ vertex or preview vertex limit exceeded.");
                    positions.Add(new MeshPoint(Coordinate(tokens[1]), Coordinate(tokens[2]), Coordinate(tokens[3])));
                    break;
                case "f":
                    if (tokens.Length < 4 || indexCount + 3L * (tokens.Length - 3) > 6_000_000)
                        throw new InvalidDataException("Invalid OBJ face or preview triangle limit exceeded.");
                    indexCount += 3 * (tokens.Length - 3);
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
        FinishGroup();
        if (groups.Count == 0) throw new InvalidDataException("SolidCraft returned no drawable triangles.");
        return new ObjMesh(groups);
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
