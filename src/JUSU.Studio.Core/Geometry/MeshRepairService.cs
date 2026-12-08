namespace JUSU.Studio.Core.Geometry;

/// <summary>Result of removing triangles that cannot be safely used for rendering or slicing.</summary>
public sealed record MeshRepairResult(
    MeshData? Mesh,
    int RemovedDegenerateTriangleCount,
    int RemovedNonFiniteTriangleCount)
{
    public int RemovedTriangleCount => RemovedDegenerateTriangleCount + RemovedNonFiniteTriangleCount;
    public bool HasRemainingGeometry => Mesh is not null;
}

/// <summary>Non-destructive mesh repair operations. Original mesh instances are never modified.</summary>
public static class MeshRepairService
{
    public static MeshRepairResult RemoveInvalidTriangles(
        MeshData mesh,
        double minimumCrossLengthSquared = 1e-20)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var report = MeshQualityAnalyzer.Analyze(mesh, minimumCrossLengthSquared);
        if (report.IsValid)
            return new MeshRepairResult(mesh, 0, 0);

        var invalidTriangles = report.Issues
            .Select(issue => issue.TriangleIndex)
            .ToHashSet();
        var repairedVertices = new List<System.Numerics.Vector3>(
            mesh.Vertices.Count - invalidTriangles.Count * 3);
        for (var triangle = 0; triangle < report.TriangleCount; triangle++)
        {
            if (invalidTriangles.Contains(triangle))
                continue;
            repairedVertices.Add(mesh.Vertices[triangle * 3]);
            repairedVertices.Add(mesh.Vertices[triangle * 3 + 1]);
            repairedVertices.Add(mesh.Vertices[triangle * 3 + 2]);
        }

        var removedNonFinite = report.Issues.Count(issue => issue.Code == "non_finite_vertex");
        var removedDegenerate = report.Issues.Count(issue => issue.Code == "degenerate_triangle");
        var repairedMesh = repairedVertices.Count == 0
            ? null
            : new MeshData(mesh.Name, repairedVertices);
        return new MeshRepairResult(repairedMesh, removedDegenerate, removedNonFinite);
    }
}
