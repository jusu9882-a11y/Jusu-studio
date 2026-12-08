using System.Numerics;

namespace JUSU.Studio.Core.Geometry;

public enum MeshValidationSeverity
{
    Warning,
    Error
}

public sealed record MeshValidationIssue(
    MeshValidationSeverity Severity,
    string Code,
    string Message,
    int? TriangleIndex = null,
    int? EdgeIndex = null);

public sealed record MeshValidationReport(
    int TriangleCount,
    MeshQualityReport Quality,
    MeshTopologyReport Topology,
    int DuplicateTriangleCount,
    IReadOnlyList<MeshValidationIssue> Issues)
{
    public bool IsGeometricallyValid => Quality.IsValid && DuplicateTriangleCount == 0;
    public bool IsClosedSolidCandidate =>
        IsGeometricallyValid &&
        Topology.IsClosedManifold &&
        Topology.HasConsistentOrientation &&
        Issues.All(issue => issue.Severity != MeshValidationSeverity.Error);
    public int ErrorCount => Issues.Count(issue => issue.Severity == MeshValidationSeverity.Error);
    public int WarningCount => Issues.Count(issue => issue.Severity == MeshValidationSeverity.Warning);
}

/// <summary>
/// Combines coordinate quality, edge-incidence and duplicate-face checks.
/// This is a mesh preflight, not a proof of geometric validity: triangle-triangle
/// self-intersections, shell nesting, and global outward orientation are not checked.
/// </summary>
public static class MeshValidationService
{
    private readonly record struct VertexKey(long X, long Y, long Z);
    private readonly record struct FaceKey(VertexKey A, VertexKey B, VertexKey C);

    public static MeshValidationReport Analyze(MeshData mesh, double weldTolerance = 1e-6)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (!double.IsFinite(weldTolerance) || weldTolerance <= 0)
            throw new ArgumentOutOfRangeException(nameof(weldTolerance));

        var quality = MeshQualityAnalyzer.Analyze(mesh);
        var topology = MeshTopologyAnalyzer.Analyze(mesh, weldTolerance);
        var issues = new List<MeshValidationIssue>();

        foreach (var issue in quality.Issues)
        {
            issues.Add(new MeshValidationIssue(
                MeshValidationSeverity.Error,
                issue.Code,
                issue.Message,
                TriangleIndex: issue.TriangleIndex));
        }

        if (topology.BoundaryEdgeCount > 0)
        {
            issues.Add(new MeshValidationIssue(
                MeshValidationSeverity.Warning,
                "boundary_edges",
                $"The mesh has {topology.BoundaryEdgeCount} boundary edge(s); it is an open surface, not a closed solid."));
        }

        if (topology.NonManifoldEdgeCount > 0)
        {
            issues.Add(new MeshValidationIssue(
                MeshValidationSeverity.Error,
                "non_manifold_edges",
                $"The mesh has {topology.NonManifoldEdgeCount} edge(s) shared by more than two triangles."));
        }

        if (topology.InconsistentOrientationEdgeCount > 0)
        {
            issues.Add(new MeshValidationIssue(
                MeshValidationSeverity.Error,
                "inconsistent_winding",
                $"The mesh has {topology.InconsistentOrientationEdgeCount} shared edge(s) whose adjacent triangles use the same direction."));
        }

        var duplicates = FindDuplicateFaces(mesh, quality, weldTolerance);
        foreach (var triangleIndex in duplicates)
        {
            issues.Add(new MeshValidationIssue(
                MeshValidationSeverity.Error,
                "duplicate_triangle",
                "This triangle duplicates an earlier face, including a reversed-winding duplicate.",
                TriangleIndex: triangleIndex));
        }

        return new MeshValidationReport(
            quality.TriangleCount,
            quality,
            topology,
            duplicates.Count,
            issues);
    }

    private static List<int> FindDuplicateFaces(MeshData mesh, MeshQualityReport quality, double tolerance)
    {
        var invalid = quality.Issues.Select(issue => issue.TriangleIndex).ToHashSet();
        var seen = new HashSet<FaceKey>();
        var duplicates = new List<int>();

        for (var triangle = 0; triangle < quality.TriangleCount; triangle++)
        {
            if (invalid.Contains(triangle))
                continue;

            var offset = triangle * 3;
            var vertices = new[]
            {
                ToKey(mesh.Vertices[offset], tolerance),
                ToKey(mesh.Vertices[offset + 1], tolerance),
                ToKey(mesh.Vertices[offset + 2], tolerance)
            };
            Array.Sort(vertices, Compare);
            var key = new FaceKey(vertices[0], vertices[1], vertices[2]);
            if (!seen.Add(key))
                duplicates.Add(triangle);
        }

        return duplicates;
    }

    private static VertexKey ToKey(Vector3 vertex, double tolerance)
    {
        static long Quantize(float value, double step)
        {
            var scaled = Math.Round((double)value / step, MidpointRounding.AwayFromZero);
            if (!double.IsFinite(scaled) || scaled < long.MinValue || scaled > long.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(step),
                    "Weld tolerance is too small for the mesh coordinate range.");
            return (long)scaled;
        }

        return new VertexKey(
            Quantize(vertex.X, tolerance),
            Quantize(vertex.Y, tolerance),
            Quantize(vertex.Z, tolerance));
    }

    private static int Compare(VertexKey left, VertexKey right)
    {
        var result = left.X.CompareTo(right.X);
        if (result != 0) return result;
        result = left.Y.CompareTo(right.Y);
        return result != 0 ? result : left.Z.CompareTo(right.Z);
    }
}
