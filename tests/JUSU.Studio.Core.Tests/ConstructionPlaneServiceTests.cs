using System.Numerics;
using JUSU.Studio.Core.Geometry;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class ConstructionPlaneServiceTests
{
    [Theory]
    [InlineData(ConstructionPlane.XY, 1f, 2f, 3f, 7f, 1f, 2f, 7f)]
    [InlineData(ConstructionPlane.XZ, 1f, 2f, 3f, 7f, 1f, 7f, 3f)]
    [InlineData(ConstructionPlane.YZ, 1f, 2f, 3f, 7f, 7f, 2f, 3f)]
    public void ProjectPoint_SetsOnlyPlaneNormalCoordinate(
        ConstructionPlane plane, float x, float y, float z, float offset,
        float expectedX, float expectedY, float expectedZ)
    {
        Assert.Equal(new Vector3(expectedX, expectedY, expectedZ),
            ConstructionPlaneService.ProjectPoint(new Vector3(x, y, z), plane, offset));
    }

    [Theory]
    [InlineData(ConstructionPlane.XY, 0f, 0f, 1f)]
    [InlineData(ConstructionPlane.XZ, 0f, 1f, 0f)]
    [InlineData(ConstructionPlane.YZ, 1f, 0f, 0f)]
    public void GetPlaneNormal_ReturnsCorrectPrincipalAxis(
        ConstructionPlane plane, float x, float y, float z)
    {
        Assert.Equal(new Vector3(x, y, z), ConstructionPlaneService.GetPlaneNormal(plane));
    }

    [Fact]
    public void ProjectPoint_RejectsNonFinitePointAndOffset()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ConstructionPlaneService.ProjectPoint(new Vector3(float.NaN, 0, 0), ConstructionPlane.XY));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ConstructionPlaneService.ProjectPoint(Vector3.Zero, ConstructionPlane.XY, float.PositiveInfinity));
    }
    [Fact]
    public void Create_NormalizesArbitraryPlaneNormal()
    {
        var plane = ConstructionPlaneService.Create(new Vector3(1, 2, 3), new Vector3(0, 0, 5));
        Assert.Equal(Vector3.UnitZ, plane.Normal);
        Assert.Equal(new Vector3(1, 2, 3), plane.Origin);
    }

    [Fact]
    public void CreateFromThreePoints_CreatesPlaneThroughPoints()
    {
        var plane = ConstructionPlaneService.CreateFromThreePoints(
            Vector3.Zero, Vector3.UnitX, Vector3.UnitY);
        Assert.Equal(Vector3.UnitZ, plane.Normal);
        Assert.Equal(0f, ConstructionPlaneService.ProjectPoint(new Vector3(2, 3, 4), plane).Z);
    }

    [Fact]
    public void Create_RejectsZeroNormalAndCollinearPoints()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ConstructionPlaneService.Create(Vector3.Zero, Vector3.Zero));
        Assert.Throws<ArgumentException>(() =>
            ConstructionPlaneService.CreateFromThreePoints(Vector3.Zero, Vector3.UnitX, Vector3.UnitX * 2));
    }

    [Fact]
    public void ProjectPoint_ProjectsOntoArbitraryPlane()
    {
        var plane = ConstructionPlaneService.Create(new Vector3(0, 0, 2), Vector3.UnitZ);
        Assert.Equal(new Vector3(3, 4, 2),
            ConstructionPlaneService.ProjectPoint(new Vector3(3, 4, 9), plane));
    }

    [Fact]
    public void TryIntersectRay_ReturnsPlaneHitAndRejectsParallelOrBehindRays()
    {
        var plane = ConstructionPlaneService.Create(new Vector3(0, 0, 5), Vector3.UnitZ);
        Assert.True(ConstructionPlaneService.TryIntersectRay(Vector3.Zero, Vector3.UnitZ, plane, out var hit));
        Assert.Equal(new Vector3(0, 0, 5), hit);
        Assert.False(ConstructionPlaneService.TryIntersectRay(Vector3.Zero, Vector3.UnitX, plane, out _));
        Assert.False(ConstructionPlaneService.TryIntersectRay(new Vector3(0, 0, 10), Vector3.UnitZ, plane, out _));
    }

    [Fact]
    public void SnapPointToPlaneGrid_KeepsPointOnAngledPlane()
    {
        var plane = ConstructionPlaneService.Create(Vector3.Zero, Vector3.Normalize(new Vector3(1, 1, 1)));
        var snapped = ConstructionPlaneService.SnapPointToPlaneGrid(new Vector3(1.2f, 2.1f, 3.4f), plane, 0.5f);
        Assert.Equal(0f, Vector3.Dot(snapped, plane.Normal), 5);
    }

    [Fact]
    public void SnapPointToPlaneGrid_RejectsInvalidIncrement()
    {
        var plane = ConstructionPlaneService.Create(Vector3.Zero, Vector3.UnitZ);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            ConstructionPlaneService.SnapPointToPlaneGrid(Vector3.One, plane, 0f));
    }

}
