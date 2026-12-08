using JUSU.Studio.Core.Geometry;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class MeshEditingServiceTests
{
    [Fact]
    public void ExtrudeFaces_ReplacesSelectedCoplanarQuadWithCapAndFourWalls()
    {
        var cube = PrimitiveFactory.CreateCube();

        var result = MeshEditingService.ExtrudeFaces(cube, [0, 1], 2f);

        // Original 12 triangles: two selected faces are replaced by two cap
        // triangles and eight wall triangles.
        Assert.Equal(20, result.Vertices.Count / 3);
        Assert.Contains(result.Vertices, vertex => vertex.Z > 2.49f);
        Assert.Equal(0, MeshQualityAnalyzer.Analyze(result).DegenerateTriangleCount);
    }

    [Fact]
    public void InsetFaces_CreatesInnerFaceAndThreeBorderQuads()
    {
        var cube = PrimitiveFactory.CreateCube();

        var result = MeshEditingService.InsetFaces(cube, [0], 0.2f);

        // One selected triangle becomes one inner triangle plus six border triangles.
        Assert.Equal(cube.Vertices.Count + 18, result.Vertices.Count);
        Assert.Equal(0, MeshQualityAnalyzer.Analyze(result).DegenerateTriangleCount);
    }

    [Fact]
    public void BevelEdges_TrimsBothAdjacentFacesAndBuildsChamferStrip()
    {
        var cube = PrimitiveFactory.CreateCube();

        var result = MeshBevelService.BevelEdges(cube, [0], 0.1f);

        Assert.True(result.Vertices.Count > cube.Vertices.Count);
        Assert.Equal(0, MeshQualityAnalyzer.Analyze(result).DegenerateTriangleCount);
    }

    [Fact]
    public void BevelEdges_RejectsBoundaryEdgesAndInvalidWidth()
    {
        var plane = PrimitiveFactory.CreatePlane();

        Assert.Throws<InvalidOperationException>(() => MeshBevelService.BevelEdges(plane, [0], 0.1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeshBevelService.BevelEdges(PrimitiveFactory.CreateCube(), [0], 0f));
    }

    [Fact]
    public void EditingRejectsInvalidFaceSelectionAndDistance()
    {
        var cube = PrimitiveFactory.CreateCube();

        Assert.Throws<ArgumentException>(() => MeshEditingService.ExtrudeFaces(cube, [], 1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeshEditingService.ExtrudeFaces(cube, [99], 1f));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeshEditingService.ExtrudeFaces(cube, [0], float.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeshEditingService.InsetFaces(cube, [0], 1f));
    }

    [Fact]
    public void ExtrudeRejectsNonCoplanarFaceSelection()
    {
        var cube = PrimitiveFactory.CreateCube();

        Assert.Throws<InvalidOperationException>(() => MeshEditingService.ExtrudeFaces(cube, [0, 2], 1f));
    }
}
