using System.Globalization;
using System.IO.Compression;
using System.Numerics;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using JUSU.Studio.Core.Scene;

namespace JUSU.Studio.Core.Geometry;

/// <summary>
/// Minimal 3MF Core 1.0 triangle-mesh exchange. Preserves build-item transforms and object names;
/// materials, textures, components, and extension namespaces are intentionally not imported.
/// </summary>
public static class ThreeMfFileService
{
    private const string ModelNamespace = "http://schemas.microsoft.com/3dmanufacturing/core/2015/02";
    private const int MaximumTriangles = 2_000_000;
    private const long MaximumModelBytes = 256L * 1024 * 1024;

    public static IReadOnlyList<SceneObject> Import(byte[] archiveBytes, string defaultName)
    {
        ArgumentNullException.ThrowIfNull(archiveBytes);
        if (archiveBytes.Length == 0) throw new InvalidDataException("The 3MF archive is empty.");
        using var archiveStream = new MemoryStream(archiveBytes, writable: false);
        using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read);
        var modelEntry = archive.GetEntry("3D/3dmodel.model")
            ?? throw new InvalidDataException("The 3MF archive has no 3D/3dmodel.model part.");
        if (modelEntry.Length <= 0 || modelEntry.Length > MaximumModelBytes)
            throw new InvalidDataException("The 3MF model part is empty or exceeds the supported size.");
        XDocument document;
        using (var stream = modelEntry.Open())
            document = XDocument.Load(stream, LoadOptions.None);
        var root = document.Root;
        XNamespace ns = ModelNamespace;
        if (root?.Name != ns + "model")
            throw new InvalidDataException("The 3MF model part has an unsupported or missing Core namespace.");
        var unitScale = GetUnitScale((string?)root.Attribute("unit"));
        var resources = root.Element(ns + "resources")
            ?? throw new InvalidDataException("The 3MF model has no resources section.");
        var objectMeshes = new Dictionary<string, (string Name, Vector3[] Vertices)>(StringComparer.Ordinal);
        foreach (var element in resources.Elements(ns + "object"))
        {
            var id = (string?)element.Attribute("id");
            if (string.IsNullOrWhiteSpace(id) || objectMeshes.ContainsKey(id))
                throw new InvalidDataException("The 3MF contains a missing or duplicate object id.");
            if (element.Element(ns + "components") is not null)
                throw new NotSupportedException("3MF component objects are not supported yet.");
            var mesh = element.Element(ns + "mesh")
                ?? throw new InvalidDataException("A 3MF object does not contain a mesh.");
            var vertexElements = mesh.Element(ns + "vertices")?.Elements(ns + "vertex").ToArray()
                ?? throw new InvalidDataException("A 3MF mesh has no vertices.");
            if (vertexElements.Length < 3 || vertexElements.Length > MaximumTriangles * 3)
                throw new InvalidDataException("The 3MF vertex count is outside supported limits.");
            var vertices = new Vector3[vertexElements.Length];
            for (var i = 0; i < vertices.Length; i++)
            {
                var v = vertexElements[i];
                vertices[i] = new Vector3(ParseFloat(v, "x"), ParseFloat(v, "y"), ParseFloat(v, "z"));
            }
            var triangles = mesh.Element(ns + "triangles")?.Elements(ns + "triangle").ToArray()
                ?? throw new InvalidDataException("A 3MF mesh has no triangles.");
            if (triangles.Length == 0 || triangles.Length > MaximumTriangles)
                throw new InvalidDataException("The 3MF triangle count is outside supported limits.");
            var expanded = new Vector3[checked(triangles.Length * 3)];
            for (var i = 0; i < triangles.Length; i++)
            {
                var t = triangles[i];
                var a = ParseIndex(t, "v1", vertices.Length);
                var b = ParseIndex(t, "v2", vertices.Length);
                var c = ParseIndex(t, "v3", vertices.Length);
                expanded[i * 3] = vertices[a];
                expanded[i * 3 + 1] = vertices[b];
                expanded[i * 3 + 2] = vertices[c];
            }
            var name = (string?)element.Attribute("name");
            objectMeshes.Add(id, (string.IsNullOrWhiteSpace(name) ? $"3MF Object {id}" : name, expanded));
        }

        var build = root.Element(ns + "build")
            ?? throw new InvalidDataException("The 3MF model has no build section.");
        var result = new List<SceneObject>();
        foreach (var item in build.Elements(ns + "item"))
        {
            var objectId = (string?)item.Attribute("objectid");
            if (string.IsNullOrWhiteSpace(objectId) || !objectMeshes.TryGetValue(objectId, out var data))
                throw new InvalidDataException("A 3MF build item references an unknown object.");
            var transform = ParseTransform((string?)item.Attribute("transform"));
            var transformed = data.Vertices.Select(v => Vector3.Transform(v, transform) * unitScale).ToArray();
            var name = data.Name == $"3MF Object {objectId}" ? (defaultName ?? "Imported 3MF") : data.Name;
            result.Add(new SceneObject(name, new MeshData(name, transformed)));
        }
        if (result.Count == 0) throw new InvalidDataException("The 3MF build contains no printable items.");
        return result;
    }

    public static async Task ExportAsync(Stream destination, IReadOnlyList<SceneObject> objects,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(objects);
        if (!destination.CanWrite) throw new ArgumentException("The destination stream must be writable.", nameof(destination));
        SceneHierarchyService.Validate(objects);
        if (objects.Count == 0) throw new InvalidDataException("The scene contains no objects to export.");
        var totalTriangles = objects.Sum(o => (long)o.Mesh.Vertices.Count / 3);
        if (totalTriangles <= 0 || totalTriangles > MaximumTriangles)
            throw new InvalidDataException("The scene triangle count is outside supported 3MF limits.");
        var matrices = SceneHierarchyService.GetWorldMatrices(objects);
        XNamespace ns = ModelNamespace;
        var resources = new XElement(ns + "resources");
        var build = new XElement(ns + "build");
        var objectId = 1;
        foreach (var item in objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var vertexMap = new Dictionary<(float X, float Y, float Z), int>();
            var vertices = new List<Vector3>();
            var triangles = new List<(int A, int B, int C)>();
            var matrix = matrices[item.Id];
            for (var i = 0; i < item.Mesh.Vertices.Count; i += 3)
            {
                var a = AddVertex(Vector3.Transform(item.Mesh.Vertices[i], matrix));
                var b = AddVertex(Vector3.Transform(item.Mesh.Vertices[i + 1], matrix));
                var c = AddVertex(Vector3.Transform(item.Mesh.Vertices[i + 2], matrix));
                triangles.Add((a, b, c));
            }
            var mesh = new XElement(ns + "mesh",
                new XElement(ns + "vertices", vertices.Select(v => new XElement(ns + "vertex",
                    new XAttribute("x", Format(v.X)), new XAttribute("y", Format(v.Y)), new XAttribute("z", Format(v.Z))))),
                new XElement(ns + "triangles", triangles.Select(t => new XElement(ns + "triangle",
                    new XAttribute("v1", t.A), new XAttribute("v2", t.B), new XAttribute("v3", t.C)))));
            resources.Add(new XElement(ns + "object", new XAttribute("id", objectId),
                new XAttribute("type", "model"), new XAttribute("name", item.Name), mesh));
            build.Add(new XElement(ns + "item", new XAttribute("objectid", objectId)));
            objectId++;

            int AddVertex(Vector3 value)
            {
                if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z))
                    throw new InvalidDataException("The scene contains non-finite transformed coordinates.");
                var key = (value.X, value.Y, value.Z);
                if (vertexMap.TryGetValue(key, out var existing)) return existing;
                var index = vertices.Count;
                vertexMap.Add(key, index);
                vertices.Add(value);
                return index;
            }
        }
        var model = new XDocument(new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(ns + "model", new XAttribute("unit", "millimeter"),
                new XAttribute(XNamespace.Xmlns + "m", ns),
                new XElement(ns + "metadata", new XAttribute("name", "Application"), "JUSU Studio"),
                resources, build));
        using var archive = new ZipArchive(destination, ZipArchiveMode.Create, leaveOpen: true);
        XNamespace contentTypesNs = "http://schemas.openxmlformats.org/package/2006/content-types";
        var types = archive.CreateEntry("[Content_Types].xml", CompressionLevel.Optimal);
        await WriteXmlAsync(types, new XDocument(new XElement(contentTypesNs + "Types",
            new XElement(contentTypesNs + "Default", new XAttribute("Extension", "rels"), new XAttribute("ContentType", "application/vnd.openxmlformats-package.relationships+xml")),
            new XElement(contentTypesNs + "Default", new XAttribute("Extension", "model"), new XAttribute("ContentType", "application/vnd.ms-package.3dmanufacturing-3dmodel+xml")))), cancellationToken);
        XNamespace relationshipsNs = "http://schemas.openxmlformats.org/package/2006/relationships";
        var rels = archive.CreateEntry("_rels/.rels", CompressionLevel.Optimal);
        await WriteXmlAsync(rels, new XDocument(new XElement(relationshipsNs + "Relationships",
            new XElement(relationshipsNs + "Relationship", new XAttribute("Target", "/3D/3dmodel.model"),
                new XAttribute("Id", "rel0"), new XAttribute("Type", "http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel")))), cancellationToken);
        var modelEntry = archive.CreateEntry("3D/3dmodel.model", CompressionLevel.Optimal);
        await WriteXmlAsync(modelEntry, model, cancellationToken);
        await destination.FlushAsync(cancellationToken);
    }

    private static async Task WriteXmlAsync(ZipArchiveEntry entry, XDocument document, CancellationToken token)
    {
        await using var stream = entry.Open();
        var settings = new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true, CloseOutput = false };
        using var writer = XmlWriter.Create(stream, settings);
        token.ThrowIfCancellationRequested();
        document.Save(writer);
        writer.Flush();
        await stream.FlushAsync(token);
    }

    private static float GetUnitScale(string? unit) => unit switch
    {
        null or "millimeter" => 1f,
        "micron" => 0.001f,
        "centimeter" => 10f,
        "inch" => 25.4f,
        "foot" => 304.8f,
        "meter" => 1000f,
        _ => throw new NotSupportedException($"3MF unit '{unit}' is not supported.")
    };

    private static int ParseIndex(XElement element, string attribute, int count)
    {
        if (!int.TryParse((string?)element.Attribute(attribute), NumberStyles.None, CultureInfo.InvariantCulture, out var index) ||
            index < 0 || index >= count)
            throw new InvalidDataException($"A 3MF triangle has an invalid {attribute} vertex index.");
        return index;
    }

    private static float ParseFloat(XElement element, string attribute)
    {
        if (!float.TryParse((string?)element.Attribute(attribute), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ||
            !float.IsFinite(value))
            throw new InvalidDataException($"A 3MF vertex has an invalid {attribute} coordinate.");
        return value;
    }

    private static Matrix4x4 ParseTransform(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Matrix4x4.Identity;
        var parts = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 12) throw new InvalidDataException("A 3MF build transform must contain 12 numbers.");
        var v = parts.Select(p => float.TryParse(p, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && float.IsFinite(n)
            ? n : throw new InvalidDataException("A 3MF build transform contains an invalid number.")).ToArray();
        return new Matrix4x4(v[0], v[1], v[2], 0, v[3], v[4], v[5], 0,
            v[6], v[7], v[8], 0, v[9], v[10], v[11], 1);
    }

    private static string Format(float value) => value.ToString("R", CultureInfo.InvariantCulture);
}
