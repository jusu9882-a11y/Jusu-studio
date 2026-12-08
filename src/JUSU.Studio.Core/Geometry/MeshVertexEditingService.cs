using System.Numerics;

namespace JUSU.Studio.Core.Geometry;

/// <summary>
/// Vertex-level editing for triangle-soup meshes. Vertex indices address unique
/// exact coordinate positions in first-seen order; duplicated triangle corners move together.
/// </summary>
public static class MeshVertexEditingService
{
    public static int UniqueVertexCount(MeshData mesh)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        return BuildIndexMap(mesh.Vertices).UniquePositions.Count;
    }

    public static MeshData MoveVertices(MeshData mesh, IEnumerable<int> vertexIndices, Vector3 offset)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (!Finite(offset)) throw new ArgumentOutOfRangeException(nameof(offset), "Vertex offset must be finite.");
        var map = BuildIndexMap(mesh.Vertices);
        var selected = ValidateSelection(vertexIndices, map.UniquePositions.Count);
        var moved = selected.ToHashSet();
        var output = mesh.Vertices.Select(vertex =>
        {
            var index = map.PositionToIndex[vertex];
            return moved.Contains(index) ? vertex + offset : vertex;
        }).ToArray();
        if (output.Any(vertex => !Finite(vertex)))
            throw new InvalidOperationException("Vertex movement would produce non-finite geometry.");
        return new MeshData($"{mesh.Name} (Vertex Move)", output);
    }

    public static MeshData ScaleVertices(MeshData mesh, IEnumerable<int> vertexIndices, float factor)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (!float.IsFinite(factor) || factor <= 0f)
            throw new ArgumentOutOfRangeException(nameof(factor), "Vertex scale must be finite and greater than zero.");
        var map = BuildIndexMap(mesh.Vertices);
        var selected = ValidateSelection(vertexIndices, map.UniquePositions.Count);
        var center = selected.Select(index => map.UniquePositions[index]).Aggregate(Vector3.Zero, (sum, p) => sum + p) / selected.Length;
        var selectedSet = selected.ToHashSet();
        var output = mesh.Vertices.Select(vertex =>
        {
            var index = map.PositionToIndex[vertex];
            return selectedSet.Contains(index) ? center + (vertex - center) * factor : vertex;
        }).ToArray();
        return new MeshData($"{mesh.Name} (Vertex Scale)", output);
    }

    private static int[] ValidateSelection(IEnumerable<int> indices, int count)
    {
        ArgumentNullException.ThrowIfNull(indices);
        var selected = indices.Distinct().Order().ToArray();
        if (selected.Length == 0) throw new ArgumentException("Select at least one vertex.", nameof(indices));
        if (selected.Any(index => index < 0 || index >= count))
            throw new ArgumentOutOfRangeException(nameof(indices), "A selected vertex index is outside the mesh.");
        return selected;
    }

    private static (List<Vector3> UniquePositions, Dictionary<Vector3, int> PositionToIndex) BuildIndexMap(IReadOnlyList<Vector3> vertices)
    {
        var unique = new List<Vector3>();
        var lookup = new Dictionary<Vector3, int>();
        foreach (var vertex in vertices)
        {
            if (!Finite(vertex)) throw new InvalidOperationException("Vertex editing requires finite mesh coordinates.");
            if (!lookup.ContainsKey(vertex))
            {
                lookup.Add(vertex, unique.Count);
                unique.Add(vertex);
            }
        }
        return (unique, lookup);
    }

    private static bool Finite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
