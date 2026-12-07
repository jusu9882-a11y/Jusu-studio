using System.Numerics;
using System.Text;
using JUSU.Studio.Core.Geometry;
using JUSU.Studio.Core.Scene;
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
    public async Task ExportStlAsync_WritesValidSingleTriangleBinaryLayout()
    {
        await using var destination = new MemoryStream();

        await MeshFileService.ExportStlAsync(destination, [CreateTriangle()]);

        Assert.Equal(134, destination.Length);
        var bytes = destination.ToArray();
        Assert.Equal(1u, BitConverter.ToUInt32(bytes, 80));
        Assert.Equal((ushort)0, BitConverter.ToUInt16(bytes, 132));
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
