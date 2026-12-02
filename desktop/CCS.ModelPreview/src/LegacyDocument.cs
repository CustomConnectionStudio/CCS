using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace CCS;

internal sealed class LegacyPart(string name, string kind, string mark, string material, MeshGeometry3D? mesh)
{
    public string Name { get; set; } = name;
    public string Kind { get; } = kind;
    public string Mark { get; set; } = mark;
    public string Material { get; set; } = material;
    public MeshGeometry3D? Mesh { get; } = mesh;
}
internal sealed record LegacyModel(string Name, LegacyPart[] Parts);
internal sealed record LegacyDocument(byte[] Original, int Active, LegacyModel[] Models)
{
    private static ReadOnlySpan<byte> Magic => "CCS-SHA256/1\n"u8;
    private const int Limit = 128_000_000;

    public static LegacyDocument Open(string path, CancellationToken token)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length is < 1 or > Limit) throw new InvalidDataException("Invalid CCS file size.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        token.ThrowIfCancellationRequested();

        var json = Payload(bytes);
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

    private static ReadOnlyMemory<byte> Payload(byte[] bytes)
    {
        ReadOnlyMemory<byte> json = bytes;
        var magic = Magic;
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
        return json;
    }

    public Task SaveCopyAsync(string path, CancellationToken token) => WriteAtomicAsync(path, Original, token);

    public async Task SaveEditedAsync(string path, CancellationToken token)
    {
        var output = await Task.Run(() =>
        {
            var root = JsonNode.Parse(Payload(Original).Span)!.AsObject();
            var models = root["Models"] as JsonArray;
            for (int i = 0; i < Models.Length; i++)
            {
                var model = models == null ? root : models[i]!.AsObject();
                var parts = model["Parts"]!.AsArray();
                for (int j = 0; j < parts.Count; j++)
                {
                    token.ThrowIfCancellationRequested();
                    var target = parts[j]!.AsObject();
                    var part = Models[i].Parts[j];
                    target["Name"] = part.Name;
                    target["Mark"] = part.Mark;
                    target["Material"] = part.Material;
                }
            }
            return Pack(root);
        }, token);
        await WriteAtomicAsync(path, output, token);
    }

    private static byte[] Pack(JsonObject root)
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(root);
        int headerSize = Magic.Length + 65;
        if (json.Length > Limit - headerSize)
            throw new InvalidDataException("CCS document exceeds the storage limit.");
        var bytes = new byte[headerSize + json.Length];
        Magic.CopyTo(bytes.AsSpan());
        var digest = Convert.ToHexString(SHA256.HashData(json));
        Encoding.ASCII.GetBytes(digest.AsSpan(), bytes.AsSpan(Magic.Length, 64));
        bytes[headerSize - 1] = 10;
        json.CopyTo(bytes, headerSize);
        return bytes;
    }

    public static Task ExportPartListAsync(string path, LegacyModel model, CancellationToken token)
    {
        static string Field(string value)
        {
            var trimmed = value.AsSpan().TrimStart();
            if (!trimmed.IsEmpty && ("=+-@".Contains(trimmed[0]) || value.StartsWith('\t') || value.StartsWith('\r')))
                value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
        var csv = new StringBuilder("Model,Mark,Name,Kind,Material,Quantity\r\n");
        foreach (var part in model.Parts)
        {
            token.ThrowIfCancellationRequested();
            csv.Append(string.Join(",", new[] { model.Name, part.Mark, part.Name, part.Kind, part.Material }.Select(Field)))
                .Append(",1\r\n");
        }
        return WriteAtomicAsync(path, Encoding.UTF8.GetBytes(csv.ToString()), token);
    }

    private static async Task WriteAtomicAsync(string path, byte[] bytes, CancellationToken token)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, bytes, token);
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
