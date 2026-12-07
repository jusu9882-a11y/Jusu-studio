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
}
