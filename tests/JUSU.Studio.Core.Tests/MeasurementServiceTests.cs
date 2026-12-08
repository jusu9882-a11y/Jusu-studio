using System.Numerics;
using JUSU.Studio.Core.Geometry;
using JUSU.Studio.Core.Scene;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class MeasurementServiceTests
{
    [Fact]
    public void Measure_Cube_ReturnsWorldSpaceDimensions()
    {
        var item = new SceneObject("Cube", PrimitiveFactory.CreateCube());

        var result = MeasurementService.Measure(item);

        Assert.Equal(new Vector3(1f), result.Dimensions);
        Assert.Equal(Vector3.Zero, result.Center);
        Assert.Equal(1.7320508f, result.BoundingBoxDiagonal, 5);
        Assert.Equal(36, result.VertexCount);
    }

    [Fact]
    public void Measure_AppliesScaleRotationAndTranslation()
    {
        var item = new SceneObject("Cube", PrimitiveFactory.CreateCube())
        {
            Transform = new SceneTransform
            {
                Position = new Vector3(3, 4, 5),
                RotationDegrees = new Vector3(0, 0, 90),
                Scale = new Vector3(2, 1, 3)
            }
        };

        var result = MeasurementService.Measure(item);

        Assert.Equal(new Vector3(1, 2, 3), result.Dimensions);
        Assert.Equal(new Vector3(3, 4, 5), result.Center);
    }

    [Theory]
    [InlineData(10f, MeasurementUnit.Millimeter, MeasurementUnit.Centimeter, 1f)]
    [InlineData(1f, MeasurementUnit.Inch, MeasurementUnit.Millimeter, 25.4f)]
    [InlineData(1f, MeasurementUnit.Foot, MeasurementUnit.Meter, 0.3048f)]
    [InlineData(1f, MeasurementUnit.Meter, MeasurementUnit.Millimeter, 1000f)]
    public void Convert_UsesCorrectUnitFactors(float value, MeasurementUnit from, MeasurementUnit to, float expected)
    {
        Assert.Equal(expected, MeasurementService.Convert(value, from, to), 5);
    }

    [Fact]
    public void Measure_UsesParentComposedWorldTransform()
    {
        var parent = new SceneObject("Parent", new MeshData("Parent", [Vector3.Zero, Vector3.UnitX, Vector3.UnitY]))
        {
            Transform = new SceneTransform { Position = new Vector3(10, 0, 0) }
        };
        var child = new SceneObject("Child", new MeshData("Child", [Vector3.Zero, Vector3.UnitX, Vector3.UnitY]))
        {
            ParentId = parent.Id,
            Transform = new SceneTransform { Position = new Vector3(2, 0, 0) }
        };

        var result = MeasurementService.Measure([parent, child], child.Id);

        Assert.Equal(new Vector3(12, 0, 0), result.Minimum);
        Assert.Equal(new Vector3(13, 1, 0), result.Maximum);
    }

    [Fact]
    public void Distance_ReturnsEuclideanDistance()
    {
        Assert.Equal(5f, MeasurementService.Distance(Vector3.Zero, new Vector3(3, 4, 0)));
    }

    [Fact]
    public void RayTriangleIntersection_HitsInteriorAndReturnsDistance()
    {
        var hit = MeasurementService.TryIntersectRayTriangle(
            new Vector3(0.25f, 0.25f, 2f), -Vector3.UnitZ,
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY, out var distance);

        Assert.True(hit);
        Assert.Equal(2f, distance, 5);
    }

    [Fact]
    public void RayTriangleIntersection_MissesOutsideTriangle()
    {
        var hit = MeasurementService.TryIntersectRayTriangle(
            new Vector3(2f, 2f, 2f), -Vector3.UnitZ,
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY, out _);

        Assert.False(hit);
    }

    [Fact]
    public void RayTriangleIntersection_RejectsBehindAndParallelTriangles()
    {
        var behind = MeasurementService.TryIntersectRayTriangle(
            new Vector3(0.25f, 0.25f, 2f), Vector3.UnitZ,
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY, out _);
        var parallel = MeasurementService.TryIntersectRayTriangle(
            new Vector3(0.25f, 0.25f, 2f), Vector3.UnitX,
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY, out _);

        Assert.False(behind);
        Assert.False(parallel);
    }

    [Fact]
    public void RayTriangleIntersection_AcceptsEdgeHit()
    {
        var hit = MeasurementService.TryIntersectRayTriangle(
            new Vector3(0.5f, 0f, 1f), -Vector3.UnitZ,
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY, out var distance);

        Assert.True(hit);
        Assert.Equal(1f, distance, 5);
    }

    [Theory]
    [InlineData(1f, MeasurementUnit.Inch, MeasurementUnit.Millimeter, 25.4f)]
    [InlineData(1f, MeasurementUnit.Foot, MeasurementUnit.Millimeter, 304.8f)]
    [InlineData(1000f, MeasurementUnit.Millimeter, MeasurementUnit.Meter, 1f)]
    public void Convert_ConvertsBetweenProjectAndDisplayUnits(float value, MeasurementUnit from, MeasurementUnit to, float expected)
    {
        Assert.Equal(expected, MeasurementService.Convert(value, from, to), 4);
    }

    [Fact]
    public void Convert_RejectsNonFiniteValue()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MeasurementService.Convert(float.NaN, MeasurementUnit.Millimeter, MeasurementUnit.Inch));
    }

    [Fact]
    public void Distance_RejectsNonFiniteCoordinates()
    {
        Assert.Throws<ArgumentException>(() =>
            MeasurementService.Distance(Vector3.Zero, new Vector3(float.PositiveInfinity, 0, 0)));
    }

    [Fact]
    public void MeasurePhysicalProperties_Cube_ReturnsSurfaceAreaAndEnclosedVolume()
    {
        var cube = new SceneObject("Cube", PrimitiveFactory.CreateCube());

        var result = MeasurementService.MeasurePhysicalProperties(cube);

        Assert.True(result.IsClosedSolid);
        Assert.Equal(6d, result.SurfaceArea, 5);
        Assert.NotNull(result.EnclosedVolume);
        Assert.Equal(1d, result.EnclosedVolume!.Value, 5);
    }

    [Fact]
    public void MeasurePhysicalProperties_OpenPlane_ReturnsAreaWithoutVolume()
    {
        var plane = new SceneObject("Plane", PrimitiveFactory.CreatePlane());

        var result = MeasurementService.MeasurePhysicalProperties(plane);

        Assert.False(result.IsClosedSolid);
        Assert.Null(result.EnclosedVolume);
        Assert.True(result.SurfaceArea > 0);
    }

    [Fact]
    public void MeasurePhysicalProperties_UsesParentComposedWorldTransform()
    {
        var parent = new SceneObject("Parent", new MeshData("Parent",
            [Vector3.Zero, Vector3.UnitX, Vector3.UnitY]))
        {
            Transform = new SceneTransform { Scale = new Vector3(2, 2, 2) }
        };
        var child = new SceneObject("Child", new MeshData("Child",
            [Vector3.Zero, Vector3.UnitX, Vector3.UnitY]))
        {
            ParentId = parent.Id
        };

        var result = MeasurementService.MeasurePhysicalProperties([parent, child], child.Id);

        Assert.Equal(2d, result.SurfaceArea, 5);
        Assert.Null(result.EnclosedVolume);
    }

    [Theory]
    [InlineData(100d, MeasurementUnit.Millimeter, MeasurementUnit.Centimeter, 1d)]
    [InlineData(1d, MeasurementUnit.Meter, MeasurementUnit.Millimeter, 1000000d)]
    public void ConvertArea_UsesSquaredLengthFactor(double value, MeasurementUnit from, MeasurementUnit to, double expected)
    {
        Assert.Equal(expected, MeasurementService.ConvertArea(value, from, to), 5);
    }

    [Theory]
    [InlineData(1000d, MeasurementUnit.Millimeter, MeasurementUnit.Centimeter, 1d)]
    [InlineData(1d, MeasurementUnit.Meter, MeasurementUnit.Millimeter, 1000000000d)]
    public void ConvertVolume_UsesCubedLengthFactor(double value, MeasurementUnit from, MeasurementUnit to, double expected)
    {
        Assert.Equal(expected, MeasurementService.ConvertVolume(value, from, to), 5);
    }

    [Fact]
    public void ConvertAreaAndVolume_RejectNegativeValues()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MeasurementService.ConvertArea(-1, MeasurementUnit.Millimeter, MeasurementUnit.Meter));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MeasurementService.ConvertVolume(-1, MeasurementUnit.Millimeter, MeasurementUnit.Meter));
    }
}
