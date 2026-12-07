using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace JUSU.Studio.Core.Scene;

/// <summary>Versioned JSON persistence for native .jusu scene projects.</summary>
public static class SceneProjectSerializer
{
    private const int CurrentFormatVersion = 2;
    private const int MaximumObjects = 1000;
    private const int MaximumVertexCountPerObject = 2_000_000;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = false,
        MaxDepth = 64
    };

    public static async Task SaveAsync(
        Stream destination,
        IReadOnlyList<SceneObject> objects,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(objects);
        var document = new ProjectDocument
        {
            FormatVersion = CurrentFormatVersion,
            Objects = objects.Select(item => new ProjectObject
            {
                Name = item.Name,
                GroupName = item.GroupName,
                IsHidden = item.IsHidden,
                IsLocked = item.IsLocked,
                MeshName = item.Mesh.Name,
                Vertices = item.Mesh.Vertices.SelectMany(vertex =>
                    new[] { vertex.X, vertex.Y, vertex.Z }).ToArray(),
                Position = ToArray(item.Transform.Position),
                RotationDegrees = ToArray(item.Transform.RotationDegrees),
                Scale = ToArray(item.Transform.Scale)
            }).ToList()
        };
        await JsonSerializer.SerializeAsync(destination, document, JsonOptions, cancellationToken);
    }

    public static async Task<List<SceneObject>> LoadAsync(
        Stream source,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var document = await JsonSerializer.DeserializeAsync<ProjectDocument>(
            source, JsonOptions, cancellationToken)
            ?? throw new InvalidDataException("The project file is empty or invalid.");

        if (document.FormatVersion is not (1 or CurrentFormatVersion))
            throw new InvalidDataException($"Unsupported JUSU project format version: {document.FormatVersion}.");
        if (document.Objects is null || document.Objects.Count > MaximumObjects)
            throw new InvalidDataException("The project contains an invalid number of scene objects.");

        var result = new List<SceneObject>(document.Objects.Count);
        foreach (var item in document.Objects)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Name) ||
                string.IsNullOrWhiteSpace(item.MeshName) || item.Vertices is null ||
                item.Vertices.Length == 0 || item.Vertices.Length % 9 != 0 ||
                item.Vertices.Length / 3 > MaximumVertexCountPerObject)
                throw new InvalidDataException("A scene object contains invalid mesh data.");

            if (item.Vertices.Any(value => !float.IsFinite(value)))
                throw new InvalidDataException("The project contains non-finite vertex coordinates.");

            var position = FromArray(item.Position, "position");
            var rotation = FromArray(item.RotationDegrees, "rotation");
            var scale = FromArray(item.Scale, "scale");
            if (scale.X <= 0 || scale.Y <= 0 || scale.Z <= 0 ||
                scale.X > 20 || scale.Y > 20 || scale.Z > 20)
                throw new InvalidDataException("The project contains an invalid object scale.");

            var vertices = new Vector3[item.Vertices.Length / 3];
            for (var i = 0; i < vertices.Length; i++)
                vertices[i] = new Vector3(item.Vertices[i * 3], item.Vertices[i * 3 + 1], item.Vertices[i * 3 + 2]);

            result.Add(new SceneObject(item.Name, new Geometry.MeshData(item.MeshName, vertices))
            {
                GroupName = string.IsNullOrWhiteSpace(item.GroupName) ? null : item.GroupName,
                IsHidden = item.IsHidden,
                IsLocked = item.IsLocked,
                Transform = new SceneTransform
                {
                    Position = position,
                    RotationDegrees = rotation,
                    Scale = scale
                }
            });
        }
        return result;
    }

    private static float[] ToArray(Vector3 value) => [value.X, value.Y, value.Z];

    private static Vector3 FromArray(float[]? values, string field)
    {
        if (values is not { Length: 3 } || values.Any(value => !float.IsFinite(value)))
            throw new InvalidDataException($"The project contains an invalid {field} vector.");
        return new Vector3(values[0], values[1], values[2]);
    }

    private sealed class ProjectDocument
    {
        public int FormatVersion { get; set; }
        public List<ProjectObject>? Objects { get; set; }
    }

    private sealed class ProjectObject
    {
        public string Name { get; set; } = string.Empty;
        public string MeshName { get; set; } = string.Empty;
        public string? GroupName { get; set; }
        public bool IsHidden { get; set; }
        public bool IsLocked { get; set; }
        public float[]? Vertices { get; set; }
        public float[]? Position { get; set; }
        public float[]? RotationDegrees { get; set; }
        public float[]? Scale { get; set; }
    }
}
