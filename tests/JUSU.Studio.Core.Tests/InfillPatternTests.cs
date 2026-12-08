using JUSU.Studio.Core.Geometry;
using JUSU.Studio.Core.Scene;
using JUSU.Studio.Slicer.Slicing;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class InfillPatternTests
{
    [Fact]
    public void Slice_GridPatternGeneratesMoreInfillSegmentsThanLines()
    {
        var item = new SceneObject("Cube", PrimitiveFactory.CreateCube());
        var lines = SlicerEngine.Slice([item], new PrintProfile
        {
            InfillDensity = 0.2f,
            BottomSolidLayers = 0,
            TopSolidLayers = 0,
            InfillPattern = InfillPattern.Lines
        });
        var grid = SlicerEngine.Slice([item], new PrintProfile
        {
            InfillDensity = 0.2f,
            InfillPattern = InfillPattern.Grid
        });

        var lineSegments = lines.Layers.SelectMany(layer => layer.Paths).Count(path => path.IsInfill);
        var gridSegments = grid.Layers.SelectMany(layer => layer.Paths).Count(path => path.IsInfill);

        Assert.True(lineSegments > 0);
        Assert.True(gridSegments > lineSegments);
    }

    [Fact]
    public void Slice_ZeroDensityProducesNoInfillForEitherPattern()
    {
        var item = new SceneObject("Cube", PrimitiveFactory.CreateCube());

        foreach (var pattern in Enum.GetValues<InfillPattern>())
        {
            var result = SlicerEngine.Slice([item], new PrintProfile
            {
                InfillDensity = 0f,
                BottomSolidLayers = 0,
                TopSolidLayers = 0,
                InfillPattern = pattern
            });

            Assert.DoesNotContain(result.Layers.SelectMany(layer => layer.Paths), path => path.IsInfill);
        }
    }

    [Fact]
    public void PrintProfile_RejectsUnknownInfillPattern()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PrintProfile { InfillPattern = (InfillPattern)999 }.Validate());
    }
}
