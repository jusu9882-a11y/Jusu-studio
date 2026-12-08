using System.Globalization;
using System.Numerics;
using System.Text;
using JUSU.Studio.Core.Scene;

namespace JUSU.Studio.Core.Geometry;

/// <summary>OBJ, STL, PLY, GLB and 3MF mesh interchange. Imported geometry is triangulated.</summary>
public static class MeshFileService
{
    private const int MaximumTriangles = 2_000_000;
    private const long MaximumFileBytes = 256L * 1024 * 1024;

    public static async Task<IReadOnlyList<SceneObject>> ImportAsync(
        Stream source, string fileName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        if (!source.CanRead) throw new ArgumentException("The source stream must be readable.", nameof(source));
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        using var memory = new MemoryStream();
        var buffer = new byte[81920];
        while (true)
        {
            var read = await source.ReadAsync(buffer.AsMemory(), cancellationToken);
            if (read == 0) break;
            if (memory.Length + read > MaximumFileBytes)
                throw new InvalidDataException("Mesh files larger than 256 MB are not supported.");
            await memory.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
        if (memory.Length == 0) throw new InvalidDataException("The mesh file is empty.");
        var bytes = memory.ToArray();
        return extension switch
        {
            ".obj" => ParseObj(bytes, Path.GetFileNameWithoutExtension(fileName)),
            ".stl" => [new Scene.SceneObject(Path.GetFileNameWithoutExtension(fileName), ParseStl(bytes))],
            ".ply" => PlyFileService.Import(bytes, Path.GetFileNameWithoutExtension(fileName)),
            ".glb" => GlbFileService.Import(bytes, Path.GetFileNameWithoutExtension(fileName)),
            ".3mf" => ThreeMfFileService.Import(bytes, Path.GetFileNameWithoutExtension(fileName)),
            _ => throw new NotSupportedException($"Unsupported mesh format: {extension}")
        };
    }

    public static async Task ExportObjAsync(Stream destination,
        IReadOnlyList<Scene.SceneObject> objects, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(objects);
        SceneHierarchyService.Validate(objects);
        var worldMatrices = SceneHierarchyService.GetWorldMatrices(objects);
        await using var writer = new StreamWriter(destination, new UTF8Encoding(false), 65536, leaveOpen: true);
        writer.WriteLine("# JUSU Studio Wavefront OBJ");
        var offset = 1;
        foreach (var item in objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            writer.WriteLine($"o {SafeName(item.Name)}");
            foreach (var vertex in item.Mesh.Vertices)
            {
                var p = Vector3.Transform(vertex, worldMatrices[item.Id]);
                writer.WriteLine(string.Create(CultureInfo.InvariantCulture, $"v {p.X:R} {p.Y:R} {p.Z:R}"));
            }
            for (var i = 0; i < item.Mesh.Vertices.Count; i += 3)
                writer.WriteLine($"f {offset + i} {offset + i + 1} {offset + i + 2}");
            offset += item.Mesh.Vertices.Count;
        }
        await writer.FlushAsync(cancellationToken);
    }

    public static Task ExportGlbAsync(Stream destination, IReadOnlyList<SceneObject> objects, CancellationToken cancellationToken = default) =>
        GlbFileService.ExportAsync(destination, objects, cancellationToken);

    public static Task ExportThreeMfAsync(Stream destination, IReadOnlyList<SceneObject> objects, CancellationToken cancellationToken = default) =>
        ThreeMfFileService.ExportAsync(destination, objects, cancellationToken);

    public static Task ExportPlyAsync(Stream destination, IReadOnlyList<SceneObject> objects, CancellationToken cancellationToken = default) =>
        PlyFileService.ExportAsync(destination, objects, cancellationToken);

    public static async Task ExportStlAsync(Stream destination,
        IReadOnlyList<Scene.SceneObject> objects, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(objects);
        var triangleCount = objects.Sum(item => item.Mesh.Vertices.Count / 3);
        if (triangleCount <= 0 || triangleCount > MaximumTriangles)
            throw new InvalidDataException("The scene has an invalid STL triangle count.");
        SceneHierarchyService.Validate(objects);
        var worldMatrices = SceneHierarchyService.GetWorldMatrices(objects);
        using var writer = new BinaryWriter(destination, Encoding.ASCII, leaveOpen: true);
        var header = new byte[80];
        Encoding.ASCII.GetBytes("JUSU Studio binary STL").CopyTo(header, 0);
        writer.Write(header);
        writer.Write((uint)triangleCount);
        foreach (var item in objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var matrix = worldMatrices[item.Id];
            var vertices = item.Mesh.Vertices;
            for (var i = 0; i < vertices.Count; i += 3)
            {
                var a = Vector3.Transform(vertices[i], matrix);
                var b = Vector3.Transform(vertices[i + 1], matrix);
                var c = Vector3.Transform(vertices[i + 2], matrix);
                var cross = Vector3.Cross(b - a, c - a);
                var normal = cross.LengthSquared() > 1e-20f ? Vector3.Normalize(cross) : Vector3.Zero;
                WriteVector(writer, normal);
                WriteVector(writer, a);
                WriteVector(writer, b);
                WriteVector(writer, c);
                writer.Write((ushort)0);
            }
        }
        await destination.FlushAsync(cancellationToken);
    }

    private static IReadOnlyList<Scene.SceneObject> ParseObj(byte[] bytes, string defaultName)
    {
        var text = Encoding.UTF8.GetString(bytes);
        var positions = new List<Vector3>();
        var groups = new List<(string Name, List<Vector3> Triangles)>();
        var currentName = string.IsNullOrWhiteSpace(defaultName) ? "Imported OBJ" : defaultName;
        var current = new List<Vector3>();
        groups.Add((currentName, current));
        foreach (var raw in text.Split('\n'))
        {
            var lineText = raw.Split('#', 2)[0].Trim().Replace('\t', ' ');
            var line = lineText.AsSpan();
            if (line.IsEmpty) continue;
            var separator = line.IndexOf(' ');
            if (separator < 0) continue;
            var keyword = line[..separator];
            var data = line[(separator + 1)..].Trim();
            if (keyword.SequenceEqual("v"))
            {
                var parts = data.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 3) throw new InvalidDataException("An OBJ vertex has fewer than three coordinates.");
                positions.Add(new Vector3(ParseFloat(parts[0]), ParseFloat(parts[1]), ParseFloat(parts[2])));
                continue;
            }
            if (keyword.SequenceEqual("o") || keyword.SequenceEqual("g"))
            {
                var name = data.ToString().Trim();
                if (current.Count > 0)
                {
                    currentName = string.IsNullOrWhiteSpace(name) ? $"Object {groups.Count + 1}" : name;
                    current = [];
                    groups.Add((currentName, current));
                }
                else if (!string.IsNullOrWhiteSpace(name))
                {
                    currentName = name;
                    groups[^1] = (currentName, current);
                }
                continue;
            }
            if (!keyword.SequenceEqual("f")) continue;
            var faceTokens = data.ToString().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (faceTokens.Length < 3) throw new InvalidDataException("An OBJ face has fewer than three vertices.");
            var indices = faceTokens.Select(token => ResolveObjIndex(token, positions.Count)).ToArray();
            for (var i = 1; i < indices.Length - 1; i++)
            {
                current.Add(positions[indices[0]]);
                current.Add(positions[indices[i]]);
                current.Add(positions[indices[i + 1]]);
                if (current.Count / 3 > MaximumTriangles)
                    throw new InvalidDataException("The OBJ contains too many triangles.");
            }
        }
        var result = groups.Where(group => group.Triangles.Count > 0)
            .Select(group => new Scene.SceneObject(group.Name, new MeshData(group.Name, group.Triangles)))
            .ToArray();
        if (result.Length == 0) throw new InvalidDataException("The OBJ file contains no triangle faces.");
        return result;
    }

    private static MeshData ParseStl(byte[] bytes)
    {
        if (bytes.Length >= 84)
        {
            var count = BitConverter.ToUInt32(bytes, 80);
            var expectedLength = 84L + count * 50L;
            if (count > 0 && count <= MaximumTriangles && expectedLength == bytes.Length)
            {
                var vertices = new List<Vector3>(checked((int)count * 3));
                using var stream = new MemoryStream(bytes, 84, bytes.Length - 84, writable: false);
                using var reader = new BinaryReader(stream);
                for (var i = 0; i < count; i++)
                {
                    _ = ReadVector(reader);
                    vertices.Add(ReadVector(reader));
                    vertices.Add(ReadVector(reader));
                    vertices.Add(ReadVector(reader));
                    _ = reader.ReadUInt16();
                }
                return new MeshData("STL Mesh", vertices);
            }
        }
        var ascii = Encoding.ASCII.GetString(bytes);
        var asciiVertices = new List<Vector3>();
        foreach (var raw in ascii.Split('\n'))
        {
            var parts = raw.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 4 && parts[0].Equals("vertex", StringComparison.OrdinalIgnoreCase))
            {
                asciiVertices.Add(new Vector3(ParseFloat(parts[1]), ParseFloat(parts[2]), ParseFloat(parts[3])));
                if (asciiVertices.Count / 3 > MaximumTriangles)
                    throw new InvalidDataException("The STL contains too many triangles.");
            }
        }
        if (asciiVertices.Count == 0 || asciiVertices.Count % 3 != 0)
            throw new InvalidDataException("The STL file is neither a valid binary STL nor a valid ASCII STL.");
        return new MeshData("STL Mesh", asciiVertices);
    }

    private static int ResolveObjIndex(string token, int vertexCount)
    {
        var slash = token.IndexOf('/');
        var value = slash >= 0 ? token[..slash] : token;
        if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) || index == 0)
            throw new InvalidDataException("The OBJ contains an invalid face index.");
        var resolved = index > 0 ? index - 1 : vertexCount + index;
        if (resolved < 0 || resolved >= vertexCount)
            throw new InvalidDataException("The OBJ face references a vertex outside the file.");
        return resolved;
    }

    private static float ParseFloat(string value)
    {
        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result) || !float.IsFinite(result))
            throw new InvalidDataException("The mesh contains an invalid coordinate.");
        return result;
    }

    private static void WriteVector(BinaryWriter writer, Vector3 value)
    {
        writer.Write(value.X); writer.Write(value.Y); writer.Write(value.Z);
    }

    private static Vector3 ReadVector(BinaryReader reader) =>
        new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    private static string SafeName(string value) =>
        string.Join('_', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
