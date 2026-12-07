using System.Numerics;

namespace JUSU.Studio.Core.Geometry;

/// <summary>Topology summary based on undirected mesh-edge incidence and face winding.</summary>
public sealed record MeshTopologyReport(
    int TriangleCount,
    int InspectedTriangleCount,
    int IgnoredInvalidTriangleCount,
    int UniqueEdgeCount,
    int BoundaryEdgeCount,
    int NonManifoldEdgeCount,
    int InconsistentOrientationEdgeCount)
{
    /// <summary>True when every inspected edge belongs to exactly two triangles and no invalid triangles were skipped.</summary>
    public bool IsClosedManifold =>
        TriangleCount > 0 &&
        IgnoredInvalidTriangleCount == 0 &&
        BoundaryEdgeCount == 0 &&
        NonManifoldEdgeCount == 0;

    /// <summary>True when every inspected two-face edge has opposing directed edge use.</summary>
    public bool HasConsistentOrientation =>
        IgnoredInvalidTriangleCount == 0 &&
        InconsistentOrientationEdgeCount == 0;
}

/// <summary>
/// Inspects triangle-soup topology by welding endpoint coordinates into tolerance-sized buckets.
/// Reports edge incidence and local face-winding consistency; it does not verify self-intersections,
/// connected components, shell nesting, or global outward orientation.
/// </summary>
public static class MeshTopologyAnalyzer
{
    private readonly record struct VertexKey(long X, long Y, long Z);
    private readonly record struct EdgeKey(VertexKey A, VertexKey B);

    public static MeshTopologyReport Analyze(MeshData mesh, double weldTolerance = 1e-6)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (!double.IsFinite(weldTolerance) || weldTolerance <= 0)
            throw new ArgumentOutOfRangeException(nameof(weldTolerance));

        var quality = MeshQualityAnalyzer.Analyze(mesh);
        var invalidTriangles = quality.Issues.Select(issue => issue.TriangleIndex).ToHashSet();
        var edgeUse = new Dictionary<EdgeKey, (int Count, int DirectionBalance)>();
        var inspected = 0;

        for (var triangle = 0; triangle < quality.TriangleCount; triangle++)
        {
            if (invalidTriangles.Contains(triangle))
                continue;

            var offset = triangle * 3;
            var a = ToKey(mesh.Vertices[offset], weldTolerance);
            var b = ToKey(mesh.Vertices[offset + 1], weldTolerance);
            var c = ToKey(mesh.Vertices[offset + 2], weldTolerance);
            AddEdge(edgeUse, a, b);
            AddEdge(edgeUse, b, c);
            AddEdge(edgeUse, c, a);
            inspected++;
        }

        return new MeshTopologyReport(
            quality.TriangleCount,
            inspected,
            invalidTriangles.Count,
            edgeUse.Count,
            edgeUse.Count(pair => pair.Value.Count == 1),
            edgeUse.Count(pair => pair.Value.Count > 2),
            edgeUse.Count(pair => pair.Value.Count == 2 && Math.Abs(pair.Value.DirectionBalance) == 2));
    }

    private static VertexKey ToKey(Vector3 vertex, double tolerance)
    {
        static long Quantize(float value, double step)
        {
            var scaled = Math.Round((double)value / step, MidpointRounding.AwayFromZero);
            if (!double.IsFinite(scaled) || scaled < long.MinValue || scaled > long.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(step), "Weld tolerance is too small for the mesh coordinate range.");
            return (long)scaled;
        }

        return new VertexKey(
            Quantize(vertex.X, tolerance),
            Quantize(vertex.Y, tolerance),
            Quantize(vertex.Z, tolerance));
    }

    private static void AddEdge(Dictionary<EdgeKey, (int Count, int DirectionBalance)> edgeUse, VertexKey first, VertexKey second)
    {
        var forward = Compare(first, second) <= 0;
        var key = forward ? new EdgeKey(first, second) : new EdgeKey(second, first);
        var current = edgeUse.GetValueOrDefault(key);
        edgeUse[key] = (current.Count + 1, current.DirectionBalance + (forward ? 1 : -1));
    }

    private static int Compare(VertexKey left, VertexKey right)
    {
        var result = left.X.CompareTo(right.X);
        if (result != 0) return result;
        result = left.Y.CompareTo(right.Y);
        return result != 0 ? result : left.Z.CompareTo(right.Z);
    }
}
