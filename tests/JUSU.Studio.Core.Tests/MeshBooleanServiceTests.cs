using System.Numerics;
using JUSU.Studio.Core.Geometry;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class MeshBooleanServiceTests
{
    private static MeshData Translate(MeshData mesh, Vector3 offset) =>
        new(mesh.Name, mesh.Vertices.Select(vertex => vertex + offset));

    private static (Vector3 Min, Vector3 Max) Bounds(MeshData mesh) =>
        (new Vector3(mesh.Vertices.Min(v => v.X), mesh.Vertices.Min(v => v.Y), mesh.Vertices.Min(v => v.Z)),
         new Vector3(mesh.Vertices.Max(v => v.X), mesh.Vertices.Max(v => v.Y), mesh.Vertices.Max(v => v.Z)));

    [Fact]
    public void Union_OverlappingCubes_ContainsCombinedBounds()
    {
        var result = MeshBooleanService.Union(PrimitiveFactory.CreateCube(),
            Translate(PrimitiveFactory.CreateCube(), new Vector3(.5f, 0, 0)));

        var (min, max) = Bounds(result);
        Assert.InRange(min.X, -.501f, -.499f);
        Assert.InRange(max.X, .999f, 1.001f);
        Assert.NotEmpty(result.Vertices);
    }

    [Fact]
    public void Subtract_OverlappingCubes_ReturnsNonEmptyMesh()
    {
        var result = MeshBooleanService.Subtract(PrimitiveFactory.CreateCube(),
            Translate(PrimitiveFactory.CreateCube(), new Vector3(.5f, 0, 0)));

        var (min, max) = Bounds(result);
        Assert.InRange(min.X, -.501f, -.499f);
        Assert.InRange(max.X, -.001f, .001f);
        Assert.NotEmpty(result.Vertices);
    }

    [Fact]
    public void Intersect_OverlappingCubes_ReturnsOverlapBounds()
    {
        var result = MeshBooleanService.Intersect(PrimitiveFactory.CreateCube(),
            Translate(PrimitiveFactory.CreateCube(), new Vector3(.5f, 0, 0)));

        var (min, max) = Bounds(result);
        Assert.InRange(min.X, -.001f, .001f);
        Assert.InRange(max.X, .499f, .501f);
        Assert.NotEmpty(result.Vertices);
    }

    [Fact]
    public void BooleanOperations_RejectOpenMeshes()
    {
        Assert.Throws<ArgumentException>(() =>
            MeshBooleanService.Union(PrimitiveFactory.CreatePlane(), PrimitiveFactory.CreateCube()));
    }

    [Fact]
    public void Intersection_RejectsDisjointEmptyResult()
    {
        var separated = Translate(PrimitiveFactory.CreateCube(), new Vector3(3, 0, 0));
        Assert.Throws<InvalidOperationException>(() =>
            MeshBooleanService.Intersect(PrimitiveFactory.CreateCube(), separated));
    }
}
