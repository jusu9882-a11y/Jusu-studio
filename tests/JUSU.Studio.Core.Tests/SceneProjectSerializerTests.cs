using System.Numerics;
using JUSU.Studio.Core.Geometry;
using JUSU.Studio.Core.Scene;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class SceneProjectSerializerTests
{
    [Fact]
    public void ValidateObjectCollection_AcceptsValidTriangleMesh()
    {
        var scene = new[] { CreateObject() };

        SceneProjectSerializer.ValidateObjectCollection(scene);
    }

    [Fact]
    public void ValidateObjectCollection_RejectsNullCollection()
    {
        Assert.Throws<ArgumentNullException>(() =>
            SceneProjectSerializer.ValidateObjectCollection(null!));
    }

    [Fact]
    public void ValidateObjectCollection_RejectsNullObject()
    {
        SceneObject[] scene = [null!];

        Assert.Throws<InvalidDataException>(() =>
            SceneProjectSerializer.ValidateObjectCollection(scene));
    }

    [Fact]
    public void ValidateObjectCollection_RejectsNonFiniteVertexCoordinates()
    {
        var mesh = new MeshData("Triangle",
        [
            Vector3.Zero,
            new Vector3(float.NaN, 0, 0),
            Vector3.UnitY
        ]);
        var scene = new[] { new SceneObject("Invalid", mesh) };

        var error = Assert.Throws<InvalidDataException>(() =>
            SceneProjectSerializer.ValidateObjectCollection(scene));

        Assert.Contains("non-finite", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ValidateObjectCollection_RejectsMissingObjectName()
    {
        var item = CreateObject();
        item.Name = " ";

        Assert.Throws<InvalidDataException>(() =>
            SceneProjectSerializer.ValidateObjectCollection([item]));
    }

    [Fact]
    public void ValidateObjectCollection_RejectsMoreThanOneThousandObjects()
    {
        var item = CreateObject();
        var scene = Enumerable.Repeat(item, 1001).ToArray();

        var error = Assert.Throws<InvalidDataException>(() =>
            SceneProjectSerializer.ValidateObjectCollection(scene));

        Assert.Contains("1,000", error.Message);
    }

    [Fact]
    public async Task SaveAsync_RejectsInvalidSceneBeforeWriting()
    {
        var item = CreateObject();
        item.Name = "";
        await using var destination = new MemoryStream();

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            SceneProjectSerializer.SaveAsync(destination, [item]));

        Assert.Equal(0, destination.Length);
    }

    [Fact]
    public async Task SaveAndLoadProjectAsync_PreservesSceneUnit()
    {
        var scene = new[] { CreateObject() };
        await using var stream = new MemoryStream();

        await SceneProjectSerializer.SaveAsync(stream, scene, MeasurementUnit.Inch);
        stream.Position = 0;
        var loaded = await SceneProjectSerializer.LoadProjectAsync(stream);

        Assert.Equal(MeasurementUnit.Inch, loaded.SceneUnit);
        Assert.Single(loaded.Objects);
    }

    private static SceneObject CreateObject()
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
