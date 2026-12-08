using System.Numerics;
using JUSU.Studio.Core.Geometry;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class MeshVertexEditingServiceTests
{
    [Fact]
    public void UniqueVertexCount_WeldsDuplicatedTriangleCornersByExactPosition()
    {
        Assert.Equal(8, MeshVertexEditingService.UniqueVertexCount(PrimitiveFactory.CreateCube()));
    }

    [Fact]
    public void MoveVertices_MovesEveryDuplicateCornerForSelectedPosition()
    {
        var cube = PrimitiveFactory.CreateCube();
        var original = cube.Vertices[0];

        var result = MeshVertexEditingService.MoveVertices(cube, [0], new Vector3(0, 0, 2));

        Assert.True(result.Vertices.Count(vertex => vertex == original + new Vector3(0, 0, 2)) > 1);
        Assert.Equal(cube.Vertices.Count, result.Vertices.Count);
    }

    [Fact]
    public void ScaleVertices_ScalesSelectedPositionsAroundTheirCentroid()
    {
        var cube = PrimitiveFactory.CreateCube();
        var result = MeshVertexEditingService.ScaleVertices(cube, [0, 1], 2f);

        Assert.Equal(cube.Vertices.Count, result.Vertices.Count);
        Assert.NotEqual(cube.Vertices[0], result.Vertices[0]);
    }

    [Fact]
    public void VertexEditing_RejectsInvalidIndicesAndScale()
    {
        var cube = PrimitiveFactory.CreateCube();
        Assert.Throws<ArgumentException>(() => MeshVertexEditingService.MoveVertices(cube, [], Vector3.One));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeshVertexEditingService.MoveVertices(cube, [99], Vector3.One));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeshVertexEditingService.ScaleVertices(cube, [0], 0f));
    }
}
