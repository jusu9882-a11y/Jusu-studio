using System.Numerics;
using JUSU.Studio.Core.Geometry;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class MeshValidationServiceTests
{
    [Fact]
    public void Analyze_Cube_ReportsClosedSolidCandidate()
    {
        var report = MeshValidationService.Analyze(PrimitiveFactory.CreateCube());

        Assert.True(report.IsGeometricallyValid);
        Assert.True(report.IsClosedSolidCandidate);
        Assert.Equal(12, report.TriangleCount);
        Assert.Equal(0, report.Topology.BoundaryEdgeCount);
        Assert.Equal(0, report.Topology.NonManifoldEdgeCount);
        Assert.Empty(report.Issues);
    }

    [Fact]
    public void Analyze_Plane_ReportsOpenBoundaryWarning()
    {
        var report = MeshValidationService.Analyze(PrimitiveFactory.CreatePlane());

        Assert.False(report.IsClosedSolidCandidate);
        Assert.Equal(4, report.Topology.BoundaryEdgeCount);
        Assert.Contains(report.Issues, issue => issue.Code == "boundary_edges"
            && issue.Severity == MeshValidationSeverity.Warning);
    }

    [Fact]
    public void Analyze_ThreeFacesSharingEdge_ReportsNonManifoldTopology()
    {
        var mesh = new MeshData("Non-manifold",
        [
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY,
            Vector3.UnitX, Vector3.Zero, Vector3.UnitZ,
            Vector3.Zero, Vector3.UnitX, -Vector3.UnitY
        ]);

        var report = MeshValidationService.Analyze(mesh);

        Assert.Equal(1, report.Topology.NonManifoldEdgeCount);
        Assert.Contains(report.Issues, issue => issue.Code == "non_manifold_edges");
        Assert.False(report.IsClosedSolidCandidate);
    }

    [Fact]
    public void Analyze_SameDirectionSharedEdge_ReportsInconsistentWinding()
    {
        var mesh = new MeshData("Bad winding",
        [
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY,
            Vector3.Zero, Vector3.UnitX, Vector3.UnitZ
        ]);

        var report = MeshValidationService.Analyze(mesh);

        Assert.Equal(1, report.Topology.InconsistentOrientationEdgeCount);
        Assert.Contains(report.Issues, issue => issue.Code == "inconsistent_winding");
    }

    [Fact]
    public void Analyze_DegenerateTriangle_ReportsTriangleIndex()
    {
        var mesh = new MeshData("Degenerate",
        [
            Vector3.Zero, Vector3.UnitX, new Vector3(2, 0, 0)
        ]);

        var report = MeshValidationService.Analyze(mesh);

        var issue = Assert.Single(report.Issues, item => item.Code == "degenerate_triangle");
        Assert.Equal(0, issue.TriangleIndex);
        Assert.Equal(MeshValidationSeverity.Error, issue.Severity);
    }

    [Fact]
    public void Analyze_NonFiniteVertex_ReportsInvalidCoordinate()
    {
        var mesh = new MeshData("Non-finite",
        [
            Vector3.Zero, new Vector3(float.NaN, 0, 0), Vector3.UnitY
        ]);

        var report = MeshValidationService.Analyze(mesh);

        Assert.Contains(report.Issues, issue => issue.Code == "non_finite_vertex");
        Assert.False(report.IsGeometricallyValid);
    }

    [Fact]
    public void Analyze_DuplicateFace_DetectsSameAndReversedWinding()
    {
        var a = Vector3.Zero;
        var b = Vector3.UnitX;
        var c = Vector3.UnitY;
        var mesh = new MeshData("Duplicate faces",
        [
            a, b, c,
            c, b, a
        ]);

        var report = MeshValidationService.Analyze(mesh);

        Assert.Equal(1, report.DuplicateTriangleCount);
        var duplicate = Assert.Single(report.Issues, issue => issue.Code == "duplicate_triangle");
        Assert.Equal(1, duplicate.TriangleIndex);
    }

    [Fact]
    public void Analyze_RejectsInvalidWeldTolerance()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MeshValidationService.Analyze(PrimitiveFactory.CreateCube(), 0));
    }

    [Fact]
    public void Analyze_DoesNotModifySourceMesh()
    {
        var mesh = PrimitiveFactory.CreateCube();
        var original = mesh.Vertices.ToArray();

        _ = MeshValidationService.Analyze(mesh);

        Assert.Equal(original, mesh.Vertices);
    }
}
