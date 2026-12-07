using JUSU.Studio.Core.Geometry;

namespace JUSU.Studio.Core.Scene;

/// <summary>A distinct editable mesh instance in a scene.</summary>
public sealed class SceneObject
{
    public SceneObject(string name, MeshData mesh)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("A scene object needs a name.", nameof(name));
        Name = name;
        Mesh = mesh ?? throw new ArgumentNullException(nameof(mesh));
    }

    public Guid Id { get; } = Guid.NewGuid();
    public string Name { get; set; }
    public string? GroupName { get; set; }
    public bool IsHidden { get; set; }
    public bool IsLocked { get; set; }
    public MeshData Mesh { get; set; }
    public SceneTransform Transform { get; set; } = new();
}
