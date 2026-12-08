using System.Numerics;
using JUSU.Studio.Core.Geometry;
using JUSU.Studio.Core.Scene;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class SceneMeshBufferBuilderTests
{
    [Fact]
    public void Build_PreallocatesExactInterleavedBufferAndAppliesWorldTransform()
    {
        var mesh = Triangle();
        var item = new SceneObject("Triangle", mesh)
        {
            Transform = new SceneTransform { Position = new Vector3(4, 5, 6) },
            Material = new SceneMaterial(new Vector3(0.1f, 0.2f, 0.3f), 0.7f, 0.25f)
        };

        var buffer = SceneMeshBufferBuilder.Build([item]);

        Assert.Equal(3 * SceneMeshBufferBuilder.FloatsPerVertex, buffer.Length);
        Assert.Equal(new Vector3(4, 5, 6), new Vector3(buffer[0], buffer[1], buffer[2]));
        Assert.Equal(new Vector3(0.1f, 0.2f, 0.3f), new Vector3(buffer[3], buffer[4], buffer[5]));
        Assert.Equal(Vector3.UnitZ, new Vector3(buffer[6], buffer[7], buffer[8]));
        Assert.Equal(0.7f, buffer[9]);
        Assert.Equal(0.25f, buffer[10]);
    }

    [Fact]
    public void Build_ExcludesEffectivelyHiddenObjectsAndHighlightsSelection()
    {
        var visible = new SceneObject("Visible", Triangle());
        var hidden = new SceneObject("Hidden", Triangle()) { IsHidden = true };

        var buffer = SceneMeshBufferBuilder.Build([visible, hidden], new HashSet<int> { 0 });

        Assert.Equal(3 * SceneMeshBufferBuilder.FloatsPerVertex, buffer.Length);
        var expected = Vector3.Lerp(visible.Material.BaseColor, new Vector3(1f, 0.48f, 0.12f), 0.42f);
        Assert.Equal(expected, new Vector3(buffer[3], buffer[4], buffer[5]));
    }

    [Fact]
    public void Build_UsesParentComposedWorldTransform()
    {
        var parent = new SceneObject("Parent", Triangle())
        {
            Transform = new SceneTransform { Position = new Vector3(10, 0, 0) }
        };
        var child = new SceneObject("Child", Triangle())
        {
            ParentId = parent.Id,
            Transform = new SceneTransform { Position = new Vector3(0, 2, 0) }
        };

        var buffer = SceneMeshBufferBuilder.Build([parent, child]);

        Assert.Equal(6 * SceneMeshBufferBuilder.FloatsPerVertex, buffer.Length);
        var childVertexOffset = 3 * SceneMeshBufferBuilder.FloatsPerVertex;
        Assert.Equal(new Vector3(10, 2, 0), new Vector3(
            buffer[childVertexOffset], buffer[childVertexOffset + 1], buffer[childVertexOffset + 2]));
    }

    [Fact]
    public void Build_RejectsInvalidHierarchy()
    {
        var item = new SceneObject("Orphan", Triangle()) { ParentId = Guid.NewGuid() };
        Assert.Throws<ArgumentException>(() => SceneMeshBufferBuilder.Build([item]));
    }


    [Fact]
    public void Build_HandlesLargeSceneWithExactBufferSize()
    {
        var triangle = new MeshData("Large", Enumerable.Range(0, 10_000)
            .SelectMany(_ => new[] { Vector3.Zero, Vector3.UnitX, Vector3.UnitY }));
        var objects = Enumerable.Range(0, 100)
            .Select(i => new SceneObject($"Object {i}", triangle))
            .ToArray();

        var buffer = SceneMeshBufferBuilder.Build(objects);

        Assert.Equal(3_000_000, buffer.Length);
        Assert.All(buffer, value => Assert.True(float.IsFinite(value)));
    }

    private static MeshData Triangle() => new("Triangle",
    [
        Vector3.Zero,
        Vector3.UnitX,
        Vector3.UnitY
    ]);
}
