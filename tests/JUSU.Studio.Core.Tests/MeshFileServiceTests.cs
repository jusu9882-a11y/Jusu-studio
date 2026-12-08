using System.Numerics;
using System.Text;
using JUSU.Studio.Core.Geometry;
using JUSU.Studio.Core.Scene;
using JUSU.Studio.Slicer.Slicing;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class MeshFileServiceTests
{
    [Fact]
    public async Task ImportAsync_ImportsObjTriangle()
    {
        const string obj = "o Triangle\nv 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n";
        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(obj));

        var imported = await MeshFileService.ImportAsync(source, "triangle.obj");

        var item = Assert.Single(imported);
        Assert.Equal("Triangle", item.Name);
        Assert.Equal(3, item.Mesh.Vertices.Count);
        Assert.Equal(Vector3.UnitX, item.Mesh.Vertices[1]);
    }

    [Fact]
    public async Task ImportAsync_RejectsObjFaceIndexOutsideVertexList()
    {
        const string obj = "v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 4\n";
        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(obj));

        var error = await Assert.ThrowsAsync<InvalidDataException>(() =>
            MeshFileService.ImportAsync(source, "invalid.obj"));

        Assert.Contains("outside", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ImportAsync_RejectsIncompleteAsciiStlTriangle()
    {
        const string stl = "solid test\n facet normal 0 0 1\n  outer loop\n   vertex 0 0 0\n   vertex 1 0 0\n  endloop\n endfacet\nendsolid test\n";
        await using var source = new MemoryStream(Encoding.ASCII.GetBytes(stl));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            MeshFileService.ImportAsync(source, "incomplete.stl"));
    }

    [Fact]
    public async Task ImportAsync_RejectsEmptyFile()
    {
        await using var source = new MemoryStream();

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            MeshFileService.ImportAsync(source, "empty.obj"));
    }

    [Fact]
    public async Task ExportObjAsync_WritesVerticesAndTriangleFace()
    {
        await using var destination = new MemoryStream();

        await MeshFileService.ExportObjAsync(destination, [CreateTriangle()]);
        destination.Position = 0;
        using var reader = new StreamReader(destination);
        var output = await reader.ReadToEndAsync();

        Assert.Contains("v 0 0 0", output);
        Assert.Contains("v 1 0 0", output);
        Assert.Contains("v 0 1 0", output);
        Assert.Contains("f 1 2 3", output);
    }

    [Fact]
    public async Task ExportObjAsync_UsesParentComposedWorldTransform()
    {
        var parent = new SceneObject("Parent", new MeshData("Parent",
            [Vector3.Zero, Vector3.UnitX, Vector3.UnitY]))
        {
            Transform = new SceneTransform { Position = new Vector3(10, 0, 0) }
        };
        var child = CreateTriangle();
        child.ParentId = parent.Id;
        child.Transform = new SceneTransform { Position = new Vector3(2, 0, 0) };
        await using var destination = new MemoryStream();

        await MeshFileService.ExportObjAsync(destination, [parent, child]);
        destination.Position = 0;
        using var reader = new StreamReader(destination);
        var output = await reader.ReadToEndAsync();

        Assert.Contains("v 12 0 0", output);
        Assert.Contains("v 13 0 0", output);
    }

    [Fact]
    public async Task ExportStlAsync_WritesValidSingleTriangleBinaryLayout()
    {
        await using var destination = new MemoryStream();

        await MeshFileService.ExportStlAsync(destination, [CreateTriangle()]);

        Assert.Equal(134, destination.Length);
        var bytes = destination.ToArray();
        Assert.Equal(1u, BitConverter.ToUInt32(bytes, 80));
        Assert.Equal((ushort)0, BitConverter.ToUInt16(bytes, 132));
    }


    [Fact]
    public async Task ImportAsync_ResolvesNegativeObjIndicesAndTriangulatesQuad()
    {
        const string obj = "v 0 0 0\nv 1 0 0\nv 1 1 0\nv 0 1 0\nf -4 -3 -2 -1\n";
        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(obj));

        var imported = await MeshFileService.ImportAsync(source, "quad.obj");

        var item = Assert.Single(imported);
        Assert.Equal(6, item.Mesh.Vertices.Count);
    }

    [Fact]
    public async Task ImportAsync_RejectsNonFiniteObjCoordinates()
    {
        const string obj = "v 0 0 NaN\nv 1 0 0\nv 0 1 0\nf 1 2 3\n";
        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(obj));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            MeshFileService.ImportAsync(source, "nan.obj"));
    }

    [Fact]
    public async Task ImportAsync_ImportsExportedBinaryStl()
    {
        await using var exported = new MemoryStream();
        await MeshFileService.ExportStlAsync(exported, [CreateTriangle()]);
        exported.Position = 0;

        var imported = await MeshFileService.ImportAsync(exported, "roundtrip.stl");

        var item = Assert.Single(imported);
        Assert.Equal(3, item.Mesh.Vertices.Count);
        Assert.Equal(Vector3.UnitX, item.Mesh.Vertices[1]);
    }

    [Fact]
    public void MeshQualityAnalyzer_ReportsValidTriangleWithoutChangingMesh()
    {
        var mesh = new MeshData("Triangle", [Vector3.Zero, Vector3.UnitX, Vector3.UnitY]);

        var report = MeshQualityAnalyzer.Analyze(mesh);

        Assert.True(report.IsValid);
        Assert.Equal(1, report.TriangleCount);
        Assert.Empty(report.Issues);
        Assert.Equal(Vector3.UnitX, mesh.Vertices[1]);
    }

    [Fact]
    public void MeshQualityAnalyzer_ReportsDegenerateTriangle()
    {
        var mesh = new MeshData("Line", [Vector3.Zero, Vector3.UnitX, new Vector3(2, 0, 0)]);

        var report = MeshQualityAnalyzer.Analyze(mesh);

        Assert.False(report.IsValid);
        Assert.Equal(1, report.DegenerateTriangleCount);
        Assert.Equal("degenerate_triangle", Assert.Single(report.Issues).Code);
    }

    [Fact]
    public void MeshQualityAnalyzer_ReportsNonFiniteCoordinates()
    {
        var mesh = new MeshData("Invalid", [Vector3.Zero, new Vector3(float.NaN, 0, 0), Vector3.UnitY]);

        var report = MeshQualityAnalyzer.Analyze(mesh);

        Assert.False(report.IsValid);
        Assert.Equal(1, report.NonFiniteVertexCount);
        Assert.Equal("non_finite_vertex", Assert.Single(report.Issues).Code);
    }

    [Fact]
    public void MeshQualityAnalyzer_RejectsInvalidThreshold()
    {
        var mesh = new MeshData("Triangle", [Vector3.Zero, Vector3.UnitX, Vector3.UnitY]);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MeshQualityAnalyzer.Analyze(mesh, double.NaN));
    }

    [Fact]
    public void MeshRepairService_RemovesDegenerateTrianglesAndPreservesValidGeometry()
    {
        var mesh = new MeshData("Mixed",
        [
            Vector3.Zero, Vector3.UnitX, new Vector3(2, 0, 0),
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY
        ]);

        var result = MeshRepairService.RemoveInvalidTriangles(mesh);

        Assert.Equal(1, result.RemovedDegenerateTriangleCount);
        Assert.Equal(0, result.RemovedNonFiniteTriangleCount);
        Assert.NotNull(result.Mesh);
        Assert.Equal(3, result.Mesh!.Vertices.Count);
        Assert.Equal(6, mesh.Vertices.Count);
    }

    [Fact]
    public void MeshRepairService_RemovesNonFiniteTriangles()
    {
        var mesh = new MeshData("Mixed",
        [
            Vector3.Zero, new Vector3(float.NaN, 0, 0), Vector3.UnitY,
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY
        ]);

        var result = MeshRepairService.RemoveInvalidTriangles(mesh);

        Assert.Equal(1, result.RemovedNonFiniteTriangleCount);
        Assert.NotNull(result.Mesh);
        Assert.Equal(3, result.Mesh!.Vertices.Count);
        Assert.True(MeshQualityAnalyzer.Analyze(result.Mesh).IsValid);
    }

    [Fact]
    public void MeshRepairService_ReturnsNullWhenEveryTriangleIsInvalid()
    {
        var mesh = new MeshData("Invalid",
        [
            Vector3.Zero, Vector3.UnitX, new Vector3(2, 0, 0)
        ]);

        var result = MeshRepairService.RemoveInvalidTriangles(mesh);

        Assert.Null(result.Mesh);
        Assert.Equal(1, result.RemovedTriangleCount);
        Assert.False(result.HasRemainingGeometry);
    }

    [Fact]
    public void MeshRepairService_LeavesValidMeshUnchanged()
    {
        var mesh = CreateTriangle();

        var result = MeshRepairService.RemoveInvalidTriangles(mesh.Mesh);

        Assert.Same(mesh.Mesh, result.Mesh);
        Assert.Equal(0, result.RemovedTriangleCount);
    }

    [Fact]
    public void MeshTopologyAnalyzer_IdentifiesBoundaryEdgesOnOpenTriangle()
    {
        var mesh = new MeshData("Open", [Vector3.Zero, Vector3.UnitX, Vector3.UnitY]);
        var report = MeshTopologyAnalyzer.Analyze(mesh);
        Assert.Equal(3, report.UniqueEdgeCount);
        Assert.Equal(3, report.BoundaryEdgeCount);
        Assert.Equal(0, report.NonManifoldEdgeCount);
        Assert.False(report.IsClosedManifold);
    }

    [Fact]
    public void MeshTopologyAnalyzer_RecognizesClosedCubeWithWeldedTriangleSoupVertices()
    {
        var report = MeshTopologyAnalyzer.Analyze(PrimitiveFactory.CreateCube());
        Assert.Equal(0, report.BoundaryEdgeCount);
        Assert.Equal(0, report.NonManifoldEdgeCount);
        Assert.True(report.IsClosedManifold);
    }

    [Fact]
    public void MeshTopologyAnalyzer_IdentifiesEdgesSharedByMoreThanTwoFaces()
    {
        var mesh = new MeshData("NonManifold",
        [
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY,
            Vector3.UnitX, Vector3.Zero, new Vector3(0, 0, 1),
            Vector3.Zero, Vector3.UnitX, new Vector3(0, -1, 0)
        ]);
        var report = MeshTopologyAnalyzer.Analyze(mesh);
        Assert.Equal(1, report.NonManifoldEdgeCount);
        Assert.False(report.IsClosedManifold);
    }

    [Fact]
    public void MeshTopologyAnalyzer_UsesWeldToleranceForSeparateTriangleSoupVertices()
    {
        var mesh = new MeshData("Welded",
        [
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY,
            new Vector3(0, 0, 0.0000001f), Vector3.UnitY, Vector3.UnitX
        ]);
        var report = MeshTopologyAnalyzer.Analyze(mesh, 1e-5);
        Assert.Equal(0, report.BoundaryEdgeCount);
        Assert.True(report.IsClosedManifold);
    }

    [Fact]
    public void MeshTopologyAnalyzer_RejectsInvalidWeldTolerance()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MeshTopologyAnalyzer.Analyze(CreateTriangle().Mesh, 0));
    }


    [Fact]
    public void MeshTopologyAnalyzer_RecognizesConsistentWindingAcrossAdjacentFaces()
    {
        var mesh = new MeshData("TwoFaces",
        [
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY,
            Vector3.UnitX, new Vector3(1, 1, 0), Vector3.UnitY
        ]);

        var report = MeshTopologyAnalyzer.Analyze(mesh);

        Assert.Equal(0, report.InconsistentOrientationEdgeCount);
        Assert.True(report.HasConsistentOrientation);
    }

    [Fact]
    public void MeshTopologyAnalyzer_DetectsAdjacentFacesWithMatchingSharedEdgeDirection()
    {
        var mesh = new MeshData("FlippedFace",
        [
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY,
            Vector3.UnitX, Vector3.UnitY, new Vector3(1, 1, 0)
        ]);

        var report = MeshTopologyAnalyzer.Analyze(mesh);

        Assert.Equal(1, report.InconsistentOrientationEdgeCount);
        Assert.False(report.HasConsistentOrientation);
    }

    [Fact]
    public void MeshTopologyAnalyzer_PrimitiveCubeHasConsistentFaceWinding()
    {
        var report = MeshTopologyAnalyzer.Analyze(PrimitiveFactory.CreateCube());

        Assert.Equal(0, report.InconsistentOrientationEdgeCount);
        Assert.True(report.HasConsistentOrientation);
    }


    [Fact]
    public void Slicer_ExcludesHiddenObjectsFromPrint()
    {
        var visible = new SceneObject("Visible", PrimitiveFactory.CreateCube());
        var hidden = new SceneObject("Hidden", PrimitiveFactory.CreateCube()) { IsHidden = true };

        var result = SlicerEngine.Slice([visible, hidden]);

        Assert.Equal(12, result.TriangleCount);
        Assert.True(result.Layers.Count > 0);
    }

    [Fact]
    public void Slicer_RejectsSceneWhenEveryObjectIsHidden()
    {
        var hidden = new SceneObject("Hidden", PrimitiveFactory.CreateCube()) { IsHidden = true };

        var error = Assert.Throws<InvalidOperationException>(() => SlicerEngine.Slice([hidden]));

        Assert.Contains("visible objects", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ImportAsync_ImportsAsciiPlyAndTriangulatesQuad()
    {
        const string ply = """
            ply
            format ascii 1.0
            element vertex 4
            property float x
            property float y
            property float z
            element face 1
            property list uchar int vertex_indices
            end_header
            0 0 0
            1 0 0
            1 1 0
            0 1 0
            4 0 1 2 3
            """;
        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(ply));

        var imported = await MeshFileService.ImportAsync(source, "quad.ply");

        var item = Assert.Single(imported);
        Assert.Equal("quad", item.Name);
        Assert.Equal(6, item.Mesh.Vertices.Count);
        Assert.Equal(Vector3.UnitX, item.Mesh.Vertices[1]);
    }

    [Fact]
    public async Task ImportAsync_ImportsGlbExportedByJusuStudio()
    {
        await using var output = new MemoryStream();
        await MeshFileService.ExportGlbAsync(output, [CreateTriangle()]);
        output.Position = 0;

        var imported = await MeshFileService.ImportAsync(output, "roundtrip.glb");

        var item = Assert.Single(imported);
        Assert.Equal(3, item.Mesh.Vertices.Count);
        Assert.Equal(Vector3.UnitX, item.Mesh.Vertices[1]);
    }

    [Fact]
    public async Task ImportAsync_RejectsBinaryPlyWithExplicitMessage()
    {
        const string header = "ply\nformat binary_little_endian 1.0\nelement vertex 3\nproperty float x\nproperty float y\nproperty float z\nelement face 1\nproperty list uchar int vertex_indices\nend_header\n";
        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(header));

        var error = await Assert.ThrowsAsync<NotSupportedException>(() =>
            MeshFileService.ImportAsync(source, "binary.ply"));

        Assert.Contains("ASCII", error.Message);
    }

    [Fact]
    public async Task ImportAsync_RejectsPlyFaceIndexOutsideVertexList()
    {
        const string ply = """
            ply
            format ascii 1.0
            element vertex 3
            property float x
            property float y
            property float z
            element face 1
            property list uchar int vertex_indices
            end_header
            0 0 0
            1 0 0
            0 1 0
            3 0 1 3
            """;
        await using var source = new MemoryStream(Encoding.UTF8.GetBytes(ply));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            MeshFileService.ImportAsync(source, "invalid.ply"));
    }

    [Fact]
    public async Task ExportPlyAsync_RoundTripsWorldTransformedTriangle()
    {
        var triangle = CreateTriangle();
        triangle.Transform = new SceneTransform { Position = new Vector3(5, 0, 0) };
        await using var output = new MemoryStream();

        await MeshFileService.ExportPlyAsync(output, [triangle]);
        output.Position = 0;
        var imported = await MeshFileService.ImportAsync(output, "export.ply");

        var item = Assert.Single(imported);
        Assert.Equal(new Vector3(5, 0, 0), item.Mesh.Vertices[0]);
        Assert.Equal(new Vector3(6, 0, 0), item.Mesh.Vertices[1]);
        Assert.Equal(new Vector3(5, 1, 0), item.Mesh.Vertices[2]);
    }

    private static SceneObject CreateTriangle()
    {
        var mesh = new MeshData("Triangle",
        [
            Vector3.Zero,
            Vector3.UnitX,
            Vector3.UnitY
        ]);
        return new SceneObject("Triangle", mesh);
    }
}
