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

    [Fact]
    public async Task SaveAndLoadProjectAsync_PreservesWorkPlanesAndActivePlane()
    {
        var scene = new[] { CreateObject() };
        var planes = new[]
        {
            new ConstructionWorkPlane("plane-a", "Front", Vector3.Zero, Vector3.UnitZ),
            new ConstructionWorkPlane("plane-b", "Angled", Vector3.One, Vector3.Normalize(Vector3.One), false)
        };
        await using var stream = new MemoryStream();

        await SceneProjectSerializer.SaveAsync(stream, scene, MeasurementUnit.Millimeter, planes, "plane-a");
        stream.Position = 0;
        var loaded = await SceneProjectSerializer.LoadProjectAsync(stream);

        Assert.Equal("plane-a", loaded.ActiveWorkPlaneId);
        Assert.Equal(2, loaded.WorkPlanes.Count);
        Assert.Equal("Front", loaded.WorkPlanes[0].Name);
        Assert.Equal(Vector3.UnitZ, loaded.WorkPlanes[0].Normal);
        Assert.False(loaded.WorkPlanes[1].IsVisible);
    }

    [Fact]
    public async Task LoadProjectAsync_VersionFourRemainsCompatibleWithoutHierarchyIds()
    {
        const string json = """
        {
          "FormatVersion": 4,
          "SceneUnit": 0,
          "WorkPlanes": [],
          "ActiveWorkPlaneId": null,
          "Objects": [
            {
              "Name": "Legacy",
              "MeshName": "Triangle",
              "GroupName": null,
              "IsHidden": false,
              "IsLocked": false,
              "Vertices": [0,0,0, 1,0,0, 0,1,0],
              "Position": [0,0,0],
              "RotationDegrees": [0,0,0],
              "Scale": [1,1,1]
            }
          ]
        }
        """;
        await using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));

        var project = await SceneProjectSerializer.LoadProjectAsync(stream);

        var item = Assert.Single(project.Objects);
        Assert.NotEqual(Guid.Empty, item.Id);
        Assert.Null(item.ParentId);
        Assert.Equal(SceneMaterial.Default, item.Material);
    }

    [Fact]
    public async Task SaveAndLoadProjectAsync_PreservesObjectMaterial()
    {
        var item = CreateObject();
        item.Material = new SceneMaterial(new Vector3(.12f, .34f, .56f), .8f, .2f);
        await using var stream = new MemoryStream();
        await SceneProjectSerializer.SaveAsync(stream, [item]);
        stream.Position = 0;

        var loaded = await SceneProjectSerializer.LoadProjectAsync(stream);
        var material = Assert.Single(loaded.Objects).Material;

        Assert.Equal(new Vector3(.12f, .34f, .56f), material.BaseColor);
        Assert.Equal(.8f, material.Metallic);
        Assert.Equal(.2f, material.Roughness);
    }

    [Fact]
    public async Task SaveAndLoadProjectAsync_PreservesObjectIdsAndParentLinks()
    {
        var parent = CreateObject();
        var child = CreateObject();
        child.Name = "Child";
        child.ParentId = parent.Id;
        await using var stream = new MemoryStream();

        await SceneProjectSerializer.SaveAsync(stream, [parent, child]);
        stream.Position = 0;
        var loaded = await SceneProjectSerializer.LoadProjectAsync(stream);

        Assert.Equal(parent.Id, loaded.Objects[0].Id);
        Assert.Equal(parent.Id, loaded.Objects[1].ParentId);
        Assert.Equal(loaded.Objects[0].Id, loaded.Objects[1].ParentId);
    }

    [Fact]
    public async Task SaveAsync_RejectsHierarchyCyclesBeforeWriting()
    {
        var parent = CreateObject();
        var child = CreateObject();
        parent.ParentId = child.Id;
        child.ParentId = parent.Id;
        await using var stream = new MemoryStream();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            SceneProjectSerializer.SaveAsync(stream, [parent, child]));
        Assert.Equal(0, stream.Length);
    }

    [Fact]
    public void ValidateWorkPlanes_RejectsDuplicateIdsAndMissingActivePlane()
    {
        var first = new ConstructionWorkPlane("same", "Front", Vector3.Zero, Vector3.UnitZ);
        var second = new ConstructionWorkPlane("same", "Top", Vector3.Zero, Vector3.UnitY);
        Assert.Throws<ArgumentException>(() =>
            SceneProjectSerializer.ValidateWorkPlanes([first, second], "same"));
        Assert.Throws<ArgumentException>(() =>
            SceneProjectSerializer.ValidateWorkPlanes([first], "missing"));
    }

    [Fact]
    public void ConstructionWorkPlane_RejectsInvalidNamesAndNormals()
    {
        Assert.Throws<ArgumentException>(() =>
            new ConstructionWorkPlane("id", " ", Vector3.Zero, Vector3.UnitZ).Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new ConstructionWorkPlane("id", "Plane", Vector3.Zero, Vector3.Zero).Validate());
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
