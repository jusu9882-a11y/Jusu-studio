using System.Numerics;

namespace JUSU.Studio.Core.Geometry;

/// <summary>A geometry issue found while inspecting a triangle mesh.</summary>
public sealed record MeshQualityIssue(int TriangleIndex, string Code, string Message);

/// <summary>Non-mutating quality summary for a triangle mesh.</summary>
public sealed record MeshQualityReport(
    int TriangleCount,
    int DegenerateTriangleCount,
    int NonFiniteVertexCount,
    IReadOnlyList<MeshQualityIssue> Issues)
{
    public bool IsValid => DegenerateTriangleCount == 0 && NonFiniteVertexCount == 0;
}

/// <summary>Checks triangle-soup meshes for non-finite coordinates and zero-area triangles.</summary>
public static class MeshQualityAnalyzer
{
    // Squared cross-product magnitude (fourth power of model units).
    private const double DefaultMinimumCrossLengthSquared = 1e-20;

    public static MeshQualityReport Analyze(
        MeshData mesh,
        double minimumCrossLengthSquared = DefaultMinimumCrossLengthSquared)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        if (!double.IsFinite(minimumCrossLengthSquared) || minimumCrossLengthSquared < 0)
            throw new ArgumentOutOfRangeException(nameof(minimumCrossLengthSquared));

        var vertices = mesh.Vertices;
        var triangleCount = vertices.Count / 3;
        var degenerateCount = 0;
        var nonFiniteVertexCount = 0;
        var issues = new List<MeshQualityIssue>();

        for (var triangle = 0; triangle < triangleCount; triangle++)
        {
            var a = vertices[triangle * 3];
            var b = vertices[triangle * 3 + 1];
            var c = vertices[triangle * 3 + 2];
            if (!IsFinite(a) || !IsFinite(b) || !IsFinite(c))
            {
                nonFiniteVertexCount += CountNonFinite(a) + CountNonFinite(b) + CountNonFinite(c);
                issues.Add(new MeshQualityIssue(
                    triangle, "non_finite_vertex",
                    "The triangle contains a non-finite vertex coordinate."));
                continue;
            }

            var abx = (double)b.X - a.X;
            var aby = (double)b.Y - a.Y;
            var abz = (double)b.Z - a.Z;
            var acx = (double)c.X - a.X;
            var acy = (double)c.Y - a.Y;
            var acz = (double)c.Z - a.Z;
            var crossX = aby * acz - abz * acy;
            var crossY = abz * acx - abx * acz;
            var crossZ = abx * acy - aby * acx;
            var crossLengthSquared = crossX * crossX + crossY * crossY + crossZ * crossZ;

            if (crossLengthSquared <= minimumCrossLengthSquared)
            {
                degenerateCount++;
                issues.Add(new MeshQualityIssue(
                    triangle, "degenerate_triangle",
                    "The triangle has zero or near-zero area."));
            }
        }

        return new MeshQualityReport(triangleCount, degenerateCount, nonFiniteVertexCount, issues);
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static int CountNonFinite(Vector3 value) =>
        (float.IsFinite(value.X) ? 0 : 1) +
        (float.IsFinite(value.Y) ? 0 : 1) +
        (float.IsFinite(value.Z) ? 0 : 1);
}
