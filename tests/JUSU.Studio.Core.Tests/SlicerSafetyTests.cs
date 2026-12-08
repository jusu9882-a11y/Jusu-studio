using System.Numerics;
using JUSU.Studio.Core.Geometry;
using JUSU.Studio.Core.Scene;
using JUSU.Studio.Slicer.Slicing;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class SlicerSafetyTests
{
    [Fact]
    public void Slice_RejectsModelThatExceedsBuildPlateWidth()
    {
        var mesh = new MeshData("Wide",
        [
            new Vector3(0, 0, 0),
            new Vector3(230, 0, 0),
            new Vector3(0, 10, 0),
            new Vector3(0, 0, 10),
            new Vector3(230, 0, 10),
            new Vector3(0, 10, 10)
        ]);
        var item = new SceneObject("Wide", mesh);

        var error = Assert.Throws<InvalidDataException>(() =>
            SlicerEngine.Slice([item], new PrintProfile { BedWidth = 220f }));

        Assert.Contains("exceeds", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Slice_RejectsModelThatExceedsBuildPlateDepth()
    {
        var mesh = new MeshData("Deep",
        [
            new Vector3(0, 0, 0),
            new Vector3(10, 0, 0),
            new Vector3(0, 10, 0),
            new Vector3(0, 0, 230),
            new Vector3(10, 0, 230),
            new Vector3(0, 10, 230)
        ]);
        var item = new SceneObject("Deep", mesh);

        var error = Assert.Throws<InvalidDataException>(() =>
            SlicerEngine.Slice([item], new PrintProfile { BedDepth = 220f }));

        Assert.Contains("exceeds", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Slice_ConvertsInchSceneCoordinatesToMillimetres()
    {
        var item = new SceneObject("Cube", PrimitiveFactory.CreateCube());

        var result = SlicerEngine.Slice(
            [item], new PrintProfile { BedWidth = 300f, BedDepth = 300f },
            MeasurementUnit.Inch);

        Assert.Equal(25.4f, result.ModelWidth, 3);
        Assert.Equal(25.4f, result.ModelDepth, 3);
        Assert.Equal(25.4f, result.ModelHeight, 3);
    }

    [Fact]
    public void Slice_UsesParentComposedWorldTransforms()
    {
        var parentMesh = new MeshData("Parent", [Vector3.Zero, Vector3.UnitX, Vector3.UnitY]);
        var parent = new SceneObject("Parent", parentMesh)
        {
            Transform = new SceneTransform { Position = new Vector3(5, 0, 0) }
        };
        var child = new SceneObject("Child", PrimitiveFactory.CreateCube()) { ParentId = parent.Id };

        var result = SlicerEngine.Slice([parent, child],
            new PrintProfile { BedWidth = 100, BedDepth = 100 });

        Assert.Equal(1.5f, result.ModelWidth, 3);
    }

    [Fact]
    public void Slice_ExcludesChildrenOfHiddenParents()
    {
        var parent = new SceneObject("Hidden parent",
            new MeshData("Parent", [Vector3.Zero, Vector3.UnitX, Vector3.UnitY])) { IsHidden = true };
        var child = new SceneObject("Child", PrimitiveFactory.CreateCube()) { ParentId = parent.Id };

        var error = Assert.Throws<InvalidOperationException>(() => SlicerEngine.Slice([parent, child]));

        Assert.Contains("visible objects", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Slice_GeneratesSolidBottomAndTopSkinsWhenInfillIsZero()
    {
        var item = new SceneObject("Cube", PrimitiveFactory.CreateCube());
        var profile = new PrintProfile
        {
            LayerHeight = 0.2f,
            InfillDensity = 0f,
            BottomSolidLayers = 1,
            TopSolidLayers = 1
        };

        var result = SlicerEngine.Slice([item], profile);

        Assert.True(result.Layers.Count >= 3);
        Assert.Contains(result.Layers[0].Paths, path => path.IsSolidSkin);
        Assert.DoesNotContain(result.Layers[1].Paths, path => path.IsInfill);
        Assert.Contains(result.Layers[^1].Paths, path => path.IsSolidSkin);
        Assert.True(result.FilamentLengthMm > 0);
    }

    [Fact]
    public void Slice_DoesNotGenerateSolidSkinsWhenSkinLayerCountsAreZero()
    {
        var item = new SceneObject("Cube", PrimitiveFactory.CreateCube());
        var profile = new PrintProfile
        {
            InfillDensity = 0f,
            BottomSolidLayers = 0,
            TopSolidLayers = 0
        };

        var result = SlicerEngine.Slice([item], profile);

        Assert.All(result.Layers, layer => Assert.DoesNotContain(layer.Paths, path => path.IsInfill));
    }

    [Fact]
    public void Slice_RejectsInvalidProfileBeforeProcessingScene()
    {
        var item = new SceneObject("Cube", PrimitiveFactory.CreateCube());

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SlicerEngine.Slice([item], new PrintProfile { InfillDensity = 1.1f }));
    }
}
