using System.Numerics;
using JUSU.Studio.Core.Geometry;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class MeshSmoothingServiceTests
{
    private static MeshData Tetrahedron() => new("Tetrahedron", [
        new(1, 1, 1), new(-1, -1, 1), new(-1, 1, -1),
        new(1, 1, 1), new(-1, 1, -1), new(1, -1, -1),
        new(1, 1, 1), new(1, -1, -1), new(-1, -1, 1),
        new(-1, -1, 1), new(1, -1, -1), new(-1, 1, -1)
    ]);

    [Fact]
    public void Smooth_PreservesTriangleCountAndSharedVertexTopology()
    {
        var original = Tetrahedron();
        var smoothed = MeshSmoothingService.Smooth(original, iterations: 2, strength: .25f, preserveBoundary: false);
        Assert.Equal(original.Vertices.Count, smoothed.Vertices.Count);
        Assert.Equal(MeshVertexEditingService.UniqueVertexCount(original),
            MeshVertexEditingService.UniqueVertexCount(smoothed));
        Assert.All(smoothed.Vertices, p => Assert.True(float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z)));
        Assert.NotEqual(original.Vertices[0], smoothed.Vertices[0]);
        Assert.Equal(smoothed.Vertices[0], smoothed.Vertices[3]);
    }

    [Fact]
    public void Smooth_PreservesBoundaryVerticesWhenRequested()
    {
        var plane = new MeshData("Plane", [
            new(0,0,0), new(1,0,0), new(1,1,0),
            new(0,0,0), new(1,1,0), new(0,1,0)
        ]);
        var result = MeshSmoothingService.Smooth(plane, preserveBoundary: true);
        Assert.Equal(plane.Vertices, result.Vertices);
    }

    [Fact]
    public void Smooth_RejectsInvalidIterationsAndStrength()
    {
        var mesh = Tetrahedron();
        Assert.Throws<ArgumentOutOfRangeException>(() => MeshSmoothingService.Smooth(mesh, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeshSmoothingService.Smooth(mesh, strength: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => MeshSmoothingService.Smooth(mesh, strength: 1.1f));
    }

    [Fact]
    public void Smooth_RejectsMalformedOrDegenerateTopology()
    {
        Assert.Throws<ArgumentException>(() => MeshSmoothingService.Smooth(new MeshData("Bad", [Vector3.Zero])));
        Assert.Throws<ArgumentException>(() => MeshSmoothingService.Smooth(
            new MeshData("Degenerate", [Vector3.Zero, Vector3.Zero, Vector3.One])));
    }
}
