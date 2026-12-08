using JUSU.Studio.Core.Geometry;

namespace JUSU.Studio.Core.Scene;

/// <summary>A distinct editable mesh instance in a scene.</summary>
public sealed class SceneObject
{
    public SceneObject(string name, MeshData mesh, Guid? id = null)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("A scene object needs a name.", nameof(name));
        Name = name;
        Mesh = mesh ?? throw new ArgumentNullException(nameof(mesh));
        Id = id ?? Guid.NewGuid();
        if (Id == Guid.Empty) throw new ArgumentException("A scene object identifier cannot be empty.", nameof(id));
    }

    public Guid Id { get; }
    public Guid? ParentId { get; set; }
    public string Name { get; set; }
    public string? GroupName { get; set; }
    public bool IsHidden { get; set; }
    public bool IsLocked { get; set; }
    public MeshData Mesh { get; set; }
    public SceneMaterial Material { get; set; } = SceneMaterial.Default;
    /// <summary>Transform relative to ParentId, or relative to world when ParentId is null.</summary>
    public SceneTransform Transform { get; set; } = new();
}
