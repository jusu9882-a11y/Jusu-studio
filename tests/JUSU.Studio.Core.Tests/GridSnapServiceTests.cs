using System.Numerics;
using JUSU.Studio.Core.Geometry;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class GridSnapServiceTests
{
    [Theory]
    [InlineData(1.24f, 0.5f, 1f)]
    [InlineData(1.26f, 0.5f, 1.5f)]
    [InlineData(-1.24f, 0.5f, -1f)]
    [InlineData(-1.26f, 0.5f, -1.5f)]
    [InlineData(0f, 1f, 0f)]
    [InlineData(12.6f, 5f, 15f)]
    public void Snap_RoundsToNearestGridIncrement(float value, float increment, float expected)
    {
        Assert.Equal(expected, GridSnapService.Snap(value, increment), 5);
    }

    [Fact]
    public void Snap_Vector3SnapsEachAxisIndependently()
    {
        var result = GridSnapService.Snap(new Vector3(1.2f, -2.7f, 4.9f), 0.5f);

        Assert.Equal(new Vector3(1f, -2.5f, 5f), result);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(-1f)]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    public void Snap_RejectsInvalidIncrement(float increment)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GridSnapService.Snap(1f, increment));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void Snap_RejectsNonFiniteCoordinate(float value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => GridSnapService.Snap(value, 1f));
    }
}
