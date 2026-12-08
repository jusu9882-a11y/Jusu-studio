using System.Globalization;
using System.Numerics;
using System.Text;
using JUSU.Studio.Core.Scene;

namespace JUSU.Studio.Core.Geometry;

/// <summary>ASCII Stanford PLY triangle/polygon mesh import and export.</summary>
public static class PlyFileService
{
    private const int MaximumVertices = 6_000_000;
    private const int MaximumFaces = 2_000_000;
    private sealed record Property(string Name, bool IsList);

    public static IReadOnlyList<SceneObject> Import(byte[] bytes, string defaultName)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var text = new UTF8Encoding(false, true).GetString(bytes);
        using var reader = new StringReader(text);
        if (!string.Equals(reader.ReadLine()?.Trim(), "ply", StringComparison.Ordinal))
            throw new InvalidDataException("The file is not a Stanford PLY document.");

        var formatSeen = false;
        var ascii = false;
        var vertexCount = -1;
        var faceCount = 0;
        var currentElement = "";
        var vertexProperties = new List<Property>();
        var faceProperties = new List<Property>();
        var headerEnded = false;
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var parts = line.Trim().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0 || parts[0] is "comment" or "obj_info") continue;
            switch (parts[0])
            {
                case "format":
                    if (parts.Length != 3 || parts[2] != "1.0" || formatSeen)
                        throw new InvalidDataException("Only PLY format version 1.0 is supported.");
                    ascii = parts[1] == "ascii";
                    if (!ascii) throw new NotSupportedException("Only ASCII PLY is supported; binary PLY import is not implemented.");
                    formatSeen = true;
                    break;
                case "element":
                    if (parts.Length != 3 || !int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var count) || count < 0)
                        throw new InvalidDataException("The PLY contains an invalid element declaration.");
                    currentElement = parts[1];
                    if (currentElement == "vertex")
                    {
                        if (count is < 1 or > MaximumVertices) throw new InvalidDataException("The PLY vertex count is outside supported limits.");
                        vertexCount = count;
                    }
                    else if (currentElement == "face")
                    {
                        if (count > MaximumFaces) throw new InvalidDataException("The PLY face count exceeds the supported limit.");
                        faceCount = count;
                    }
                    break;
                case "property":
                    if (parts.Length == 3)
                    {
                        var property = new Property(parts[2], false);
                        if (currentElement == "vertex") vertexProperties.Add(property);
                        else if (currentElement == "face") faceProperties.Add(property);
                    }
                    else if (parts.Length == 5 && parts[1] == "list")
                    {
                        var property = new Property(parts[4], true);
                        if (currentElement == "vertex" && property.IsList)
                            throw new InvalidDataException("List-valued PLY vertex properties are unsupported.");
                        if (currentElement == "face") faceProperties.Add(property);
                    }
                    else throw new InvalidDataException("The PLY contains an invalid property declaration.");
                    break;
                case "end_header":
                    headerEnded = true;
                    goto HeaderComplete;
                default:
                    throw new InvalidDataException($"Unsupported PLY header directive '{parts[0]}'.");
            }
        }
    HeaderComplete:
        if (!headerEnded || !formatSeen || vertexCount < 3)
            throw new InvalidDataException("The PLY header is incomplete or has no vertices.");
        var xIndex = vertexProperties.FindIndex(p => p.Name == "x");
        var yIndex = vertexProperties.FindIndex(p => p.Name == "y");
        var zIndex = vertexProperties.FindIndex(p => p.Name == "z");
        if (xIndex < 0 || yIndex < 0 || zIndex < 0)
            throw new InvalidDataException("PLY vertices must define x, y and z properties.");

        var vertices = new Vector3[vertexCount];
        for (var i = 0; i < vertexCount; i++)
        {
            var values = ReadDataLine(reader, vertexProperties.Count, "vertex");
            vertices[i] = new Vector3(ParseFloat(values[xIndex]), ParseFloat(values[yIndex]), ParseFloat(values[zIndex]));
        }

        var indexProperty = faceProperties.Find(p => p.IsList && p.Name is "vertex_indices" or "vertex_index");
        if (faceCount > 0 && indexProperty is null)
            throw new InvalidDataException("PLY faces must define a vertex_indices list property.");
        var triangles = new List<Vector3>();
        var listIndex = faceProperties.IndexOf(indexProperty!);
        for (var face = 0; face < faceCount; face++)
        {
            var tokens = ReadDataLine(reader, faceProperties.Count == 0 ? 0 : -1, "face");
            if (listIndex < 0 || listIndex >= tokens.Length ||
                !int.TryParse(tokens[listIndex], NumberStyles.None, CultureInfo.InvariantCulture, out var count) ||
                count < 3 || listIndex + count >= tokens.Length)
                throw new InvalidDataException("The PLY contains an invalid face index list.");
            var indices = new int[count];
            for (var i = 0; i < count; i++)
            {
                if (!int.TryParse(tokens[listIndex + 1 + i], NumberStyles.Integer, CultureInfo.InvariantCulture, out indices[i]) ||
                    indices[i] < 0 || indices[i] >= vertices.Length)
                    throw new InvalidDataException("A PLY face references a vertex outside the file.");
            }
            for (var i = 1; i < indices.Length - 1; i++)
            {
                triangles.Add(vertices[indices[0]]);
                triangles.Add(vertices[indices[i]]);
                triangles.Add(vertices[indices[i + 1]]);
                if (triangles.Count / 3 > MaximumFaces)
                    throw new InvalidDataException("The triangulated PLY exceeds the supported face limit.");
            }
        }
        if (triangles.Count == 0) throw new InvalidDataException("The PLY file contains no polygon faces.");
        var name = string.IsNullOrWhiteSpace(defaultName) ? "Imported PLY" : defaultName;
        return [new SceneObject(name, new MeshData(name, triangles))];
    }

    public static async Task ExportAsync(Stream destination, IReadOnlyList<SceneObject> objects,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(objects);
        SceneHierarchyService.Validate(objects);
        var totalVertices = objects.Sum(item => item.Mesh.Vertices.Count);
        var totalFaces = totalVertices / 3;
        if (totalVertices < 3 || totalVertices % 3 != 0 || totalFaces > MaximumFaces)
            throw new InvalidDataException("The scene has an invalid PLY triangle count.");
        var matrices = SceneHierarchyService.GetWorldMatrices(objects);
        await using var writer = new StreamWriter(destination, new UTF8Encoding(false), 65536, leaveOpen: true);
        await writer.WriteLineAsync("ply");
        await writer.WriteLineAsync("format ascii 1.0");
        await writer.WriteLineAsync("comment Exported by JUSU Studio");
        await writer.WriteLineAsync($"element vertex {totalVertices}");
        await writer.WriteLineAsync("property float x");
        await writer.WriteLineAsync("property float y");
        await writer.WriteLineAsync("property float z");
        await writer.WriteLineAsync($"element face {totalFaces}");
        await writer.WriteLineAsync("property list uchar int vertex_indices");
        await writer.WriteLineAsync("end_header");
        var offset = 0;
        foreach (var item in objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var vertex in item.Mesh.Vertices)
            {
                var point = Vector3.Transform(vertex, matrices[item.Id]);
                if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z))
                    throw new InvalidDataException("A scene mesh contains non-finite coordinates.");
                await writer.WriteLineAsync(FormattableString.Invariant($"{point.X:R} {point.Y:R} {point.Z:R}"));
            }
            offset += item.Mesh.Vertices.Count;
        }
        offset = 0;
        foreach (var item in objects)
        {
            for (var i = 0; i < item.Mesh.Vertices.Count; i += 3)
            {
                cancellationToken.ThrowIfCancellationRequested();
                await writer.WriteLineAsync(FormattableString.Invariant($"3 {offset + i} {offset + i + 1} {offset + i + 2}"));
            }
            offset += item.Mesh.Vertices.Count;
        }
        await writer.FlushAsync(cancellationToken);
    }

    private static string[] ReadDataLine(StringReader reader, int expectedCount, string element)
    {
        var line = reader.ReadLine();
        while (line is not null && (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith('#')))
            line = reader.ReadLine();
        if (line is null) throw new InvalidDataException($"The PLY ended before all {element} records were read.");
        var tokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (expectedCount >= 0 && tokens.Length != expectedCount)
            throw new InvalidDataException($"A PLY {element} record has an unexpected property count.");
        return tokens;
    }

    private static float ParseFloat(string value)
    {
        if (!float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) || !float.IsFinite(parsed))
            throw new InvalidDataException("The PLY contains a non-finite or invalid coordinate.");
        return parsed;
    }
}
