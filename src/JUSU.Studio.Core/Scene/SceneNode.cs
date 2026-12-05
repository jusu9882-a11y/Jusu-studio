namespace JUSU.Studio.Core.Scene;

/// <summary>A named item in the editable scene hierarchy.</summary>
public sealed class SceneNode
{
    private readonly List<SceneNode> _children = [];

    public SceneNode(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A scene item needs a name.", nameof(name));
        Name = name;
    }

    public string Name { get; set; }
    public SceneTransform Transform { get; set; } = new();
    public IReadOnlyList<SceneNode> Children => _children;

    public void AddChild(SceneNode child)
    {
        ArgumentNullException.ThrowIfNull(child);
        if (ReferenceEquals(child, this) || IsAncestorOf(child, this))
            throw new InvalidOperationException("A scene hierarchy cannot contain a cycle.");
        if (_children.Contains(child)) return;
        _children.Add(child);
    }

    public bool RemoveChild(SceneNode child) => _children.Remove(child);

    private static bool IsAncestorOf(SceneNode candidate, SceneNode node)
    {
        foreach (var child in candidate._children)
            if (ReferenceEquals(child, node) || IsAncestorOf(child, node)) return true;
        return false;
    }
}
