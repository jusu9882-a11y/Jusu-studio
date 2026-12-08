using System.Numerics;

namespace JUSU.Studio.Core.Geometry;

/// <summary>
/// Uniform Laplacian smoothing for triangle meshes. Connectivity and triangle order are
/// preserved. Boundary vertices can be pinned to reduce open-surface shrinkage.
/// </summary>
public static class MeshSmoothingService
{
    public static MeshData Smooth(
        MeshData mesh,
        int iterations = 1,
        float strength = 0.25f,
        bool preserveBoundary = true)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (mesh.Vertices.Count == 0 || mesh.Vertices.Count % 3 != 0)
            throw new ArgumentException("Smoothing requires a non-empty triangle mesh.", nameof(mesh));
        if (iterations < 1 || iterations > 100)
            throw new ArgumentOutOfRangeException(nameof(iterations), "Iterations must be between 1 and 100.");
        if (!float.IsFinite(strength) || strength <= 0f || strength > 1f)
            throw new ArgumentOutOfRangeException(nameof(strength), "Smoothing strength must be greater than zero and at most one.");

        var positions = new List<Vector3>();
        var indexByPosition = new Dictionary<Vector3, int>();
        var triangleIndices = new int[mesh.Vertices.Count];
        for (var i = 0; i < mesh.Vertices.Count; i++)
        {
            var p = mesh.Vertices[i];
            if (!Finite(p)) throw new InvalidOperationException("Smoothing requires finite vertex coordinates.");
            if (!indexByPosition.TryGetValue(p, out var index))
            {
                index = positions.Count;
                indexByPosition.Add(p, index);
                positions.Add(p);
            }
            triangleIndices[i] = index;
        }

        var neighbors = Enumerable.Range(0, positions.Count).Select(_ => new HashSet<int>()).ToArray();
        var edgeUse = new Dictionary<(int A, int B), int>();
        for (var i = 0; i < triangleIndices.Length; i += 3)
        {
            var a = triangleIndices[i];
            var b = triangleIndices[i + 1];
            var c = triangleIndices[i + 2];
            if (a == b || b == c || c == a)
                throw new ArgumentException("Smoothing requires non-degenerate triangle topology.", nameof(mesh));
            AddEdge(a, b);
            AddEdge(b, c);
            AddEdge(c, a);
        }

        var boundary = new HashSet<int>();
        foreach (var (edge, count) in edgeUse)
        {
            if (count > 2)
                throw new ArgumentException("Smoothing does not accept non-manifold edges.", nameof(mesh));
            if (count == 1)
            {
                boundary.Add(edge.A);
                boundary.Add(edge.B);
            }
        }

        var current = positions.ToArray();
        for (var iteration = 0; iteration < iterations; iteration++)
        {
            var next = (Vector3[])current.Clone();
            for (var vertex = 0; vertex < current.Length; vertex++)
            {
                if (neighbors[vertex].Count == 0 || (preserveBoundary && boundary.Contains(vertex))) continue;
                var average = Vector3.Zero;
                foreach (var neighbor in neighbors[vertex]) average += current[neighbor];
                average /= neighbors[vertex].Count;
                next[vertex] = Vector3.Lerp(current[vertex], average, strength);
                if (!Finite(next[vertex]))
                    throw new InvalidOperationException("Smoothing produced non-finite geometry.");
            }
            current = next;
        }

        var output = triangleIndices.Select(index => current[index]).ToArray();
        for (var i = 0; i < output.Length; i += 3)
        {
            var cross = Vector3.Cross(output[i + 1] - output[i], output[i + 2] - output[i]);
            if (!Finite(cross) || cross.LengthSquared() <= 1e-20f)
                throw new InvalidOperationException("Smoothing would collapse a triangle; reduce the strength or iteration count.");
        }
        return new MeshData($"{mesh.Name} (Smoothed)", output);

        void AddEdge(int first, int second)
        {
            neighbors[first].Add(second);
            neighbors[second].Add(first);
            var key = first < second ? (first, second) : (second, first);
            edgeUse[key] = edgeUse.GetValueOrDefault(key) + 1;
        }
    }

    private static bool Finite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
