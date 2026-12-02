using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CCS;

internal sealed record LegacyPart(string Name, string Kind, string Mark, string Material, MeshGeometry3D? Mesh);
internal sealed record LegacyModel(string Name, LegacyPart[] Parts);
internal sealed record LegacyDocument(byte[] Original, int Active, LegacyModel[] Models)
{
    private const int Limit = 128_000_000;

    public static LegacyDocument Open(string path, CancellationToken token)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is < 1 or > Limit) throw new InvalidDataException("Invalid CCS file size.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        token.ThrowIfCancellationRequested();

        ReadOnlyMemory<byte> json = bytes;
        var magic = "CCS-SHA256/1\n"u8;
        if (bytes.AsSpan().StartsWith(magic))
        {
            int offset = magic.Length + 65;
            if (bytes.Length <= offset || bytes[offset - 1] != 10)
                throw new InvalidDataException("Malformed CCS integrity header.");
            json = bytes.AsMemory(offset);
            var expected = Convert.ToHexString(SHA256.HashData(json.Span));
            var actual = System.Text.Encoding.ASCII.GetString(bytes, magic.Length, 64);
            if (!expected.Equals(actual, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("CCS checksum mismatch.");
        }
        if (json.Span.StartsWith(new byte[] { 239, 187, 191 })) json = json[3..];
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        int count = 0, triangles = 0;
        LegacyModel ReadModel(JsonElement model)
        {
            if (Text(model, "Format", "") != "CCS.VB" ||
                model.GetProperty("Schema").GetInt32() is < 1 or > 24)
                throw new InvalidDataException("Unsupported CCS model format or schema.");
            var parts = new List<LegacyPart>();
            foreach (var part in model.GetProperty("Parts").EnumerateArray())
            {
                token.ThrowIfCancellationRequested();
                if (++count > 2000) throw new InvalidDataException("CCS part limit exceeded.");
                parts.Add(ReadPart(part, ref triangles, token));
            }
            return new LegacyModel(Text(model, "Name", "Model"), parts.ToArray());
        }

        if (!root.TryGetProperty("DocumentFormat", out var format))
            return new LegacyDocument(bytes, 0, [ReadModel(root)]);
        if (format.GetString() != "CCS.MULTIMODEL" || root.GetProperty("DocumentSchema").GetInt32() != 1)
            throw new InvalidDataException("Unsupported CCS document format or schema.");
        var models = root.GetProperty("Models");
        var active = root.GetProperty("ActiveModelIndex").GetInt32();
        if (models.GetArrayLength() is < 1 or > 30 || active < 0 || active >= models.GetArrayLength())
            throw new InvalidDataException("Invalid CCS model list or active model.");
        return new LegacyDocument(bytes, active, models.EnumerateArray().Select(ReadModel).ToArray());
    }

    public async Task SaveCopyAsync(string path, CancellationToken token)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, Original, token);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static LegacyPart ReadPart(JsonElement part, ref int total, CancellationToken token)
    {
        var kind = Text(part, "Kind", "Unknown");
        var mesh = new MeshGeometry3D { Positions = new Point3DCollection(), TriangleIndices = new Int32Collection() };
        var origin = part.TryGetProperty("Position", out var p) ? Point(p) : new Point3D();
        var plane = Text(part, "WorkPlane", "XY");
        double radians = Number(part, "Rotation") * Math.PI / 180;
        double sin = Math.Sin(radians), cos = Math.Cos(radians);

        Point3D World(Point3D point)
        {
            double x = point.X * cos - point.Y * sin;
            double y = point.X * sin + point.Y * cos;
            var direction = plane switch
            {
                "XZ" => new Vector3D(x, -point.Z, y),
                "YZ" => new Vector3D(point.Z, x, y),
                _ => new Vector3D(x, y, point.Z)
            };
            return origin + direction;
        }

        if (plane is "XY" or "XZ" or "YZ" or "")
        {
            if (kind == "ImportedStep" && part.TryGetProperty("NativePreview", out var preview)
                && preview.ValueKind == JsonValueKind.Array)
            {
                if (preview.GetArrayLength() > 500_000 - total)
                    throw new InvalidDataException("CCS triangle limit exceeded.");
                foreach (var face in preview.EnumerateArray())
                {
                    token.ThrowIfCancellationRequested();
                    foreach (var name in new[] { "A", "B", "C" })
                    {
                        mesh.TriangleIndices.Add(mesh.Positions.Count);
                        mesh.Positions.Add(World(Point(face.GetProperty(name))));
                    }
                }
            }
            else if (kind == "Plate" && !HasItems(part, "Boundary") && !HasItems(part, "Holes") && !HasItems(part, "Pockets"))
            {
                var length = Number(part, "Length");
                var width = Number(part, "Width");
                var height = Number(part, "Height");
                if (length > 0 && width > 0 && height > 0)
                {
                    mesh.Positions = new Point3DCollection(new Point3D[]
                    {
                        new(0,0,0), new(length,0,0), new(length,width,0), new(0,width,0),
                        new(0,0,height), new(length,0,height), new(length,width,height), new(0,width,height)
                    }.Select(World));
                    mesh.TriangleIndices = new Int32Collection(new[]
                    {
                        0,2,1, 0,3,2, 4,5,6, 4,6,7, 0,1,5, 0,5,4,
                        1,2,6, 1,6,5, 2,3,7, 2,7,6, 3,0,4, 3,4,7
                    });
                }
            }
        }

        total += mesh.TriangleIndices.Count / 3;
        if (total > 500_000) throw new InvalidDataException("CCS triangle limit exceeded.");
        mesh.Freeze();
        return new LegacyPart(Text(part, "Name", kind), kind, Text(part, "Mark", ""), Text(part, "Material", ""),
            mesh.TriangleIndices.Count > 0 ? mesh : null);
    }

    private static bool HasItems(JsonElement item, string name) =>
        item.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null && value.GetArrayLength() > 0;

    private static string Text(JsonElement item, string name, string fallback) =>
        item.TryGetProperty(name, out var value) ? value.GetString() ?? fallback : fallback;

    private static double Number(JsonElement item, string name)
    {
        double value = item.TryGetProperty(name, out var number) ? number.GetDouble() : 0;
        return double.IsFinite(value) && Math.Abs(value) <= 1e12
            ? value : throw new InvalidDataException($"Invalid CCS coordinate or dimension: {name}.");
    }

    private static Point3D Point(JsonElement point) => new(Number(point, "X"), Number(point, "Y"), Number(point, "Z"));
}
