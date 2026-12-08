using System.Numerics;

namespace JUSU.Studio.Core.Geometry;

/// <summary>
/// Non-destructive triangle-soup editing operations. Face indices refer to the
/// zero-based triangle order in MeshData.Vertices (three vertices per face).
/// </summary>
public static class MeshEditingService
{
    private const float MinimumAreaSquared = 1e-16f;

    /// <summary>
    /// Extrudes a connected, consistently oriented coplanar face selection.
    /// The selected source faces are replaced by translated cap faces and side walls.
    /// </summary>
    public static MeshData ExtrudeFaces(MeshData mesh, IEnumerable<int> faceIndices, float distance)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(faceIndices);
        if (!float.IsFinite(distance) || MathF.Abs(distance) <= 1e-8f)
            throw new ArgumentOutOfRangeException(nameof(distance), "Extrusion distance must be finite and non-zero.");

        var selected = ValidateSelection(mesh, faceIndices);
        var vertices = mesh.Vertices;
        var normals = selected.Select(i => FaceNormal(vertices, i)).ToArray();
        var normal = Vector3.Normalize(normals.Aggregate(Vector3.Zero, (sum, item) => sum + item));
        if (!float.IsFinite(normal.X) || normals.Any(n => Vector3.Dot(n, normal) < 0.999f))
            throw new InvalidOperationException("Extrusion currently requires consistently oriented coplanar faces.");

        var selectedSet = selected.ToHashSet();
        var output = new List<Vector3>(vertices.Count + selected.Length * 12);
        for (var face = 0; face < vertices.Count / 3; face++)
        {
            if (!selectedSet.Contains(face))
            {
                output.Add(vertices[face * 3]);
                output.Add(vertices[face * 3 + 1]);
                output.Add(vertices[face * 3 + 2]);
            }
        }

        var edgeUse = new Dictionary<EdgeKey, (Vector3 A, Vector3 B, int Count)>();
        foreach (var face in selected)
        {
            var i = face * 3;
            var a = vertices[i]; var b = vertices[i + 1]; var c = vertices[i + 2];
            var offset = normal * distance;
            var aa = a + offset; var bb = b + offset; var cc = c + offset;
            output.AddRange([aa, bb, cc]);
            AddEdge(edgeUse, a, b); AddEdge(edgeUse, b, c); AddEdge(edgeUse, c, a);
        }

        foreach (var edge in edgeUse.Values)
        {
            if (edge.Count != 1) continue;
            var a = edge.A; var b = edge.B;
            var aa = a + normal * distance; var bb = b + normal * distance;
            output.AddRange([a, b, bb, a, bb, aa]);
        }

        return new MeshData($"{mesh.Name} (Extruded)", output);
    }

    /// <summary>
    /// Insets each selected triangle toward its centroid. The operation creates
    /// a smaller inner face and a triangulated border, preserving the source plane.
    /// Amount is the fraction of each centroid-to-vertex vector removed (0..0.95).
    /// </summary>
    public static MeshData InsetFaces(MeshData mesh, IEnumerable<int> faceIndices, float amount)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(faceIndices);
        if (!float.IsFinite(amount) || amount <= 0f || amount >= 0.95f)
            throw new ArgumentOutOfRangeException(nameof(amount), "Inset amount must be greater than zero and less than 0.95.");

        var selected = ValidateSelection(mesh, faceIndices).ToHashSet();
        var source = mesh.Vertices;
        var output = new List<Vector3>(source.Count + selected.Count * 18);
        for (var face = 0; face < source.Count / 3; face++)
        {
            var i = face * 3;
            var a = source[i]; var b = source[i + 1]; var c = source[i + 2];
            if (!selected.Contains(face))
            {
                output.AddRange([a, b, c]);
                continue;
            }

            var center = (a + b + c) / 3f;
            var ia = Vector3.Lerp(a, center, amount);
            var ib = Vector3.Lerp(b, center, amount);
            var ic = Vector3.Lerp(c, center, amount);
            output.AddRange([ia, ib, ic]);
            output.AddRange([a, b, ib, a, ib, ia]);
            output.AddRange([b, c, ic, b, ic, ib]);
            output.AddRange([c, a, ia, c, ia, ic]);
        }

        return new MeshData($"{mesh.Name} (Inset)", output);
    }

    private static int[] ValidateSelection(MeshData mesh, IEnumerable<int> faceIndices)
    {
        var selected = faceIndices.Distinct().Order().ToArray();
        if (selected.Length == 0) throw new ArgumentException("Select at least one face.", nameof(faceIndices));
        var count = mesh.Vertices.Count / 3;
        if (selected.Any(index => index < 0 || index >= count))
            throw new ArgumentOutOfRangeException(nameof(faceIndices), "A selected face index is outside the mesh.");
        foreach (var index in selected) _ = FaceNormal(mesh.Vertices, index);
        return selected;
    }

    private static Vector3 FaceNormal(IReadOnlyList<Vector3> vertices, int face)
    {
        var i = face * 3;
        var a = vertices[i]; var b = vertices[i + 1]; var c = vertices[i + 2];
        if (!IsFinite(a) || !IsFinite(b) || !IsFinite(c))
            throw new InvalidOperationException("Mesh editing does not accept non-finite vertices.");
        var cross = Vector3.Cross(b - a, c - a);
        if (!IsFinite(cross) || cross.LengthSquared() <= MinimumAreaSquared)
            throw new InvalidOperationException("Mesh editing does not accept degenerate faces.");
        return Vector3.Normalize(cross);
    }

    private static void AddEdge(Dictionary<EdgeKey, (Vector3 A, Vector3 B, int Count)> edges, Vector3 a, Vector3 b)
    {
        var key = EdgeKey.Create(a, b);
        if (edges.TryGetValue(key, out var existing))
            edges[key] = (existing.A, existing.B, existing.Count + 1);
        else
            edges.Add(key, (a, b, 1));
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private readonly record struct EdgeKey(long AX, long AY, long AZ, long BX, long BY, long BZ)
    {
        public static EdgeKey Create(Vector3 a, Vector3 b)
        {
            var left = (a.X, a.Y, a.Z);
            var right = (b.X, b.Y, b.Z);
            if (Comparer<(float, float, float)>.Default.Compare(left, right) > 0)
                (a, b) = (b, a);
            return new EdgeKey(BitConverter.SingleToInt32Bits(a.X), BitConverter.SingleToInt32Bits(a.Y),
                BitConverter.SingleToInt32Bits(a.Z), BitConverter.SingleToInt32Bits(b.X),
                BitConverter.SingleToInt32Bits(b.Y), BitConverter.SingleToInt32Bits(b.Z));
        }
    }
}
