using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using JUSU.Studio.Core.Geometry;

namespace JUSU.Studio.Core.Scene;

/// <summary>Versioned JSON persistence for native .jusu scene projects.</summary>
public sealed record SceneProjectData(IReadOnlyList<SceneObject> Objects, MeasurementUnit SceneUnit, IReadOnlyList<ConstructionWorkPlane> WorkPlanes, string? ActiveWorkPlaneId);

public static class SceneProjectSerializer
{
    private const int CurrentFormatVersion = 6;
    private const int MaximumWorkPlanes = 64;
    private const int MaximumObjects = 1000;
    private const int MaximumVertexCountPerObject = 2_000_000;
    private const long MaximumTotalVertexCount = 5_000_000;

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
        => await SaveAsync(destination, objects, MeasurementUnit.Millimeter, cancellationToken);

    public static Task SaveAsync(
        Stream destination,
        IReadOnlyList<SceneObject> objects,
        MeasurementUnit sceneUnit,
        CancellationToken cancellationToken = default)
        => SaveAsync(destination, objects, sceneUnit, Array.Empty<ConstructionWorkPlane>(), null, cancellationToken);

    public static async Task SaveAsync(
        Stream destination,
        IReadOnlyList<SceneObject> objects,
        MeasurementUnit sceneUnit,
        IReadOnlyList<ConstructionWorkPlane> workPlanes,
        string? activeWorkPlaneId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (!Enum.IsDefined(sceneUnit)) throw new ArgumentOutOfRangeException(nameof(sceneUnit));
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(workPlanes);
        ValidateObjectCollection(objects);
        SceneHierarchyService.Validate(objects);
        ValidateWorkPlanes(workPlanes, activeWorkPlaneId);
        var document = new ProjectDocument
        {
            FormatVersion = CurrentFormatVersion,
            SceneUnit = sceneUnit,
            ActiveWorkPlaneId = activeWorkPlaneId,
            WorkPlanes = workPlanes.Select(item => new ProjectWorkPlane
            {
                Id = item.Id, Name = item.Name, Origin = ToArray(item.Origin),
                Normal = ToArray(item.Normal), IsVisible = item.IsVisible
            }).ToList(),
            Objects = objects.Select(item => new ProjectObject
            {
                Id = item.Id,
                ParentId = item.ParentId,
                Name = item.Name,
                GroupName = item.GroupName,
                IsHidden = item.IsHidden,
                IsLocked = item.IsLocked,
                MaterialColor = ToArray(item.Material.BaseColor),
                MaterialMetallic = item.Material.Metallic,
                MaterialRoughness = item.Material.Roughness,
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
        => (await LoadProjectAsync(source, cancellationToken)).Objects.ToList();

    public static async Task<SceneProjectData> LoadProjectAsync(
        Stream source,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var document = await JsonSerializer.DeserializeAsync<ProjectDocument>(
            source, JsonOptions, cancellationToken)
            ?? throw new InvalidDataException("The project file is empty or invalid.");

        if (document.FormatVersion is not (1 or 2 or 3 or 4 or 5 or CurrentFormatVersion))
            throw new InvalidDataException($"Unsupported JUSU project format version: {document.FormatVersion}.");
        if (document.Objects is null || document.Objects.Count > MaximumObjects)
            throw new InvalidDataException("The project contains an invalid number of scene objects.");

        var sceneUnit = document.FormatVersion < 3 ? MeasurementUnit.Millimeter : document.SceneUnit;
        if (!Enum.IsDefined(sceneUnit)) throw new InvalidDataException("The project contains an unsupported scene unit.");
        var result = new List<SceneObject>(document.Objects.Count);
        long totalVertexCount = 0;
        foreach (var item in document.Objects)
        {
            if (item is null || string.IsNullOrWhiteSpace(item.Name) ||
                string.IsNullOrWhiteSpace(item.MeshName) || item.Vertices is null ||
                item.Vertices.Length == 0 || item.Vertices.Length % 9 != 0 ||
                item.Vertices.Length / 3 > MaximumVertexCountPerObject)
                throw new InvalidDataException("A scene object contains invalid mesh data.");

            totalVertexCount += item.Vertices.Length / 3;
            if (totalVertexCount > MaximumTotalVertexCount)
                throw new InvalidDataException($"The project exceeds the {MaximumTotalVertexCount:N0}-vertex scene limit.");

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

            var objectId = document.FormatVersion >= 5 ? item.Id : Guid.NewGuid();
            if (objectId == Guid.Empty) throw new InvalidDataException("The project contains an invalid scene object identifier.");
            result.Add(new SceneObject(item.Name, new Geometry.MeshData(item.MeshName, vertices), objectId)
            {
                ParentId = document.FormatVersion >= 5 ? item.ParentId : null,
                GroupName = string.IsNullOrWhiteSpace(item.GroupName) ? null : item.GroupName,
                IsHidden = item.IsHidden,
                IsLocked = item.IsLocked,
                Material = ReadMaterial(item, document.FormatVersion),
                Transform = new SceneTransform
                {
                    Position = position,
                    RotationDegrees = rotation,
                    Scale = scale
                }
            });
        }
        try { SceneHierarchyService.Validate(result); }
        catch (ArgumentException ex) { throw new InvalidDataException($"The project contains an invalid scene hierarchy: {ex.Message}", ex); }

        var workPlanes = document.FormatVersion < 4
            ? new List<ConstructionWorkPlane>()
            : (document.WorkPlanes ?? throw new InvalidDataException("The project work-plane collection is missing."))
                .Select(item =>
                {
                    if (item is null) throw new InvalidDataException("The project contains an invalid work plane.");
                    try
                    {
                        return new ConstructionWorkPlane(item.Id, item.Name,
                            FromArray(item.Origin, "work-plane origin"),
                            FromArray(item.Normal, "work-plane normal"), item.IsVisible).Validate();
                    }
                    catch (ArgumentException ex)
                    {
                        throw new InvalidDataException($"The project contains an invalid work plane: {ex.Message}", ex);
                    }
                }).ToList();
        try { ValidateWorkPlanes(workPlanes, document.FormatVersion < 4 ? null : document.ActiveWorkPlaneId); }
        catch (ArgumentException ex) { throw new InvalidDataException(ex.Message, ex); }
        return new SceneProjectData(result, sceneUnit, workPlanes,
            document.FormatVersion < 4 ? null : document.ActiveWorkPlaneId);
    }

    private static SceneMaterial ReadMaterial(ProjectObject item, int formatVersion)
    {
        if (formatVersion < 6) return SceneMaterial.Default;
        try
        {
            var color = FromArray(item.MaterialColor, "material color");
            return new SceneMaterial(color, item.MaterialMetallic, item.MaterialRoughness);
        }
        catch (ArgumentException ex)
        {
            throw new InvalidDataException($"The project contains an invalid material: {ex.Message}", ex);
        }
    }

    public static void ValidateWorkPlanes(IReadOnlyList<ConstructionWorkPlane> workPlanes, string? activeWorkPlaneId)
    {
        ArgumentNullException.ThrowIfNull(workPlanes);
        if (workPlanes.Count > MaximumWorkPlanes)
            throw new ArgumentException($"A project can contain at most {MaximumWorkPlanes} work planes.", nameof(workPlanes));
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in workPlanes)
        {
            if (item is null) throw new ArgumentException("A work plane cannot be null.", nameof(workPlanes));
            item.Validate();
            if (!ids.Add(item.Id)) throw new ArgumentException("Work-plane identifiers must be unique.", nameof(workPlanes));
        }
        if (activeWorkPlaneId is not null && !ids.Contains(activeWorkPlaneId))
            throw new ArgumentException("The active work plane must refer to a saved work plane.", nameof(activeWorkPlaneId));
    }

    public static void ValidateObjectCollection(IReadOnlyList<SceneObject> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        if (objects.Count > MaximumObjects)
            throw new InvalidDataException("A scene can contain at most 1,000 objects.");

        long totalVertexCount = 0;
        foreach (var item in objects)
        {
            if (item is null)
                throw new InvalidDataException("A scene cannot contain a null object.");
            if (item.Material is null)
                throw new InvalidDataException("A scene object must have a valid material.");

            var vertexCount = item.Mesh.Vertices.Count;
            if (vertexCount == 0 || vertexCount % 3 != 0 ||
                vertexCount > MaximumVertexCountPerObject)
                throw new InvalidDataException("A scene object contains an invalid or oversized mesh.");

            totalVertexCount += vertexCount;
            if (totalVertexCount > MaximumTotalVertexCount)
                throw new InvalidDataException($"The scene exceeds the {MaximumTotalVertexCount:N0}-vertex limit.");

            if (item.Mesh.Vertices.Any(vertex =>
                    !float.IsFinite(vertex.X) || !float.IsFinite(vertex.Y) || !float.IsFinite(vertex.Z)))
                throw new InvalidDataException("The scene contains non-finite vertex coordinates.");

            if (string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.Mesh.Name))
                throw new InvalidDataException("Every scene object must have a name and mesh name.");
        }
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
        public MeasurementUnit SceneUnit { get; set; } = MeasurementUnit.Millimeter;
        public List<ProjectWorkPlane>? WorkPlanes { get; set; } = [];
        public string? ActiveWorkPlaneId { get; set; }
        public List<ProjectObject>? Objects { get; set; }
    }

    private sealed class ProjectWorkPlane
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public float[]? Origin { get; set; }
        public float[]? Normal { get; set; }
        public bool IsVisible { get; set; } = true;
    }

    private sealed class ProjectObject
    {
        public Guid Id { get; set; }
        public Guid? ParentId { get; set; }
        public string Name { get; set; } = string.Empty;
        public string MeshName { get; set; } = string.Empty;
        public string? GroupName { get; set; }
        public bool IsHidden { get; set; }
        public bool IsLocked { get; set; }
        public float[]? MaterialColor { get; set; }
        public float MaterialMetallic { get; set; }
        public float MaterialRoughness { get; set; } = 0.65f;
        public float[]? Vertices { get; set; }
        public float[]? Position { get; set; }
        public float[]? RotationDegrees { get; set; }
        public float[]? Scale { get; set; }
    }
}
