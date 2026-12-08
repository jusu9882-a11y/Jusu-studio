using System.Numerics;

namespace JUSU.Studio.Core.Geometry;

/// <summary>Edge bevel operation for triangle meshes with explicitly shared vertices.</summary>
public static class MeshBevelService
{
    /// <summary>
    /// Chamfers selected manifold edges. Edge indices follow first-seen triangle edge order.
    /// Width is a fraction of edge length and must be between 0 and 0.45.
    /// </summary>
    public static MeshData BevelEdges(MeshData mesh, IEnumerable<int> edgeIndices, float width)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(edgeIndices);
        if (!float.IsFinite(width) || width <= 0f || width >= 0.45f)
            throw new ArgumentOutOfRangeException(nameof(width), "Bevel width must be greater than zero and less than 0.45.");

        var source = mesh.Vertices;
        var edges = new List<Edge>();
        var lookup = new Dictionary<EdgeKey, int>();
        var faceEdges = new int[source.Count / 3, 3];

        for (var face = 0; face < source.Count / 3; face++)
        {
            var i = face * 3;
            var points = new[] { source[i], source[i + 1], source[i + 2] };
            if (points.Any(p => !Finite(p)))
                throw new InvalidOperationException("Beveling requires finite mesh coordinates.");
            var cross = Vector3.Cross(points[1] - points[0], points[2] - points[0]);
            if (!Finite(cross) || cross.LengthSquared() <= 1e-16f)
                throw new InvalidOperationException("Beveling does not accept degenerate faces.");
            for (var side = 0; side < 3; side++)
            {
                var a = points[side];
                var b = points[(side + 1) % 3];
                var key = EdgeKey.Create(a, b);
                if (!lookup.TryGetValue(key, out var edgeIndex))
                {
                    edgeIndex = edges.Count;
                    lookup.Add(key, edgeIndex);
                    edges.Add(new Edge(key.A, key.B));
                }
                edges[edgeIndex].Adjacent.Add(new AdjacentFace(face, a, b));
                faceEdges[face, side] = edgeIndex;
            }
        }

        var selected = edgeIndices.Distinct().Order().ToArray();
        if (selected.Length == 0) throw new ArgumentException("Select at least one edge.", nameof(edgeIndices));
        if (selected.Any(index => index < 0 || index >= edges.Count))
            throw new ArgumentOutOfRangeException(nameof(edgeIndices), "A selected edge index is outside the mesh.");
        foreach (var index in selected)
            if (edges[index].Adjacent.Count != 2)
                throw new InvalidOperationException("Only manifold edges shared by exactly two faces can be beveled.");

        var selectedSet = selected.ToHashSet();
        var trims = new Dictionary<(int Face, int Edge, Vector3 Endpoint), Vector3>();
        for (var edgeIndex = 0; edgeIndex < edges.Count; edgeIndex++)
        {
            if (!selectedSet.Contains(edgeIndex)) continue;
            var edge = edges[edgeIndex];
            foreach (var adjacent in edge.Adjacent)
            {
                var i = adjacent.Face * 3;
                var center = (source[i] + source[i + 1] + source[i + 2]) / 3f;
                trims[(adjacent.Face, edgeIndex, adjacent.A)] = Trim(adjacent.A, adjacent.B, center, width);
                trims[(adjacent.Face, edgeIndex, adjacent.B)] = Trim(adjacent.B, adjacent.A, center, width);
            }
        }

        var output = new List<Vector3>(source.Count + selected.Length * 6);
        for (var face = 0; face < source.Count / 3; face++)
        {
            var i = face * 3;
            var points = new[] { source[i], source[i + 1], source[i + 2] };
            var polygon = new List<Vector3>(6);
            for (var corner = 0; corner < 3; corner++)
            {
                var incomingSide = (corner + 2) % 3;
                var incomingEdge = faceEdges[face, incomingSide];
                var outgoingEdge = faceEdges[face, corner];
                var incoming = selectedSet.Contains(incomingEdge)
                    ? trims[(face, incomingEdge, points[corner])] : points[corner];
                var outgoing = selectedSet.Contains(outgoingEdge)
                    ? trims[(face, outgoingEdge, points[corner])] : points[corner];
                AddDistinct(polygon, incoming);
                AddDistinct(polygon, outgoing);
            }
            if (polygon.Count > 1 && polygon[0] == polygon[^1]) polygon.RemoveAt(polygon.Count - 1);
            for (var p = 1; p < polygon.Count - 1; p++)
                output.AddRange([polygon[0], polygon[p], polygon[p + 1]]);
        }

        foreach (var edgeIndex in selected)
        {
            var adjacent = edges[edgeIndex].Adjacent;
            var first = adjacent[0];
            var second = adjacent[1];
            var a0 = trims[(first.Face, edgeIndex, first.A)];
            var b0 = trims[(first.Face, edgeIndex, first.B)];
            var a1 = trims[(second.Face, edgeIndex, first.A)];
            var b1 = trims[(second.Face, edgeIndex, first.B)];
            output.AddRange([a0, b0, b1, a0, b1, a1]);
        }

        return new MeshData($"{mesh.Name} (Beveled)", output);
    }

    private static Vector3 Trim(Vector3 endpoint, Vector3 other, Vector3 center, float width)
    {
        var along = Vector3.Lerp(endpoint, other, width);
        return Vector3.Lerp(along, center, width);
    }

    private static void AddDistinct(List<Vector3> points, Vector3 point)
    {
        if (points.Count == 0 || points[^1] != point) points.Add(point);
    }

    private static bool Finite(Vector3 p) =>
        float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z);

    private sealed class Edge(Vector3 a, Vector3 b)
    {
        public Vector3 A { get; } = a;
        public Vector3 B { get; } = b;
        public List<AdjacentFace> Adjacent { get; } = [];
    }

    private readonly record struct AdjacentFace(int Face, Vector3 A, Vector3 B);

    private readonly record struct EdgeKey(Vector3 A, Vector3 B)
    {
        public static EdgeKey Create(Vector3 a, Vector3 b) =>
            Compare(a, b) <= 0 ? new(a, b) : new(b, a);

        private static int Compare(Vector3 a, Vector3 b)
        {
            var x = a.X.CompareTo(b.X);
            if (x != 0) return x;
            var y = a.Y.CompareTo(b.Y);
            return y != 0 ? y : a.Z.CompareTo(b.Z);
        }
    }
}
