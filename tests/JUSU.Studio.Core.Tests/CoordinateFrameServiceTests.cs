using System.Numerics;
using JUSU.Studio.Core.Geometry;
using JUSU.Studio.Core.Scene;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class CoordinateFrameServiceTests
{
    [Fact]
    public void WorkPlaneFrame_RoundTripsPointsAndDirections()
    {
        var workPlane = new ConstructionWorkPlane(
            "plane-1", "Angled datum", new Vector3(10, -4, 7), new Vector3(1, 2, 3));
        var frame = CoordinateFrameService.FromWorkPlane(workPlane);
        var localPoint = new Vector3(2.5f, -8, 1.25f);
        var worldPoint = CoordinateFrameService.LocalPointToWorld(localPoint, frame);
        AssertVectorNear(localPoint, CoordinateFrameService.WorldPointToLocal(worldPoint, frame));

        var localDirection = new Vector3(0.5f, -1, 2);
        var worldDirection = CoordinateFrameService.LocalDirectionToWorld(localDirection, frame);
        AssertVectorNear(localDirection, CoordinateFrameService.WorldDirectionToLocal(worldDirection, frame));
    }

    [Fact]
    public void WorkPlaneFrame_UsesPlaneOriginAndNormal()
    {
        var origin = new Vector3(3, 4, 5);
        var normal = Vector3.Normalize(new Vector3(1, 1, 1));
        var frame = CoordinateFrameService.FromWorkPlane(
            new ConstructionWorkPlane("plane-2", "Datum", origin, normal));
        AssertVectorNear(origin, frame.Origin);
        AssertVectorNear(normal, frame.ZAxis);
    }

    [Fact]
    public void Conversion_RejectsNonOrthonormalFrame()
    {
        var invalid = new CoordinateFrame3D(Vector3.Zero, Vector3.UnitX, Vector3.UnitX, Vector3.UnitZ);
        Assert.Throws<ArgumentException>(() =>
            CoordinateFrameService.LocalPointToWorld(Vector3.One, invalid));
    }

    [Fact]
    public void Conversion_RejectsNonFinitePoint()
    {
        var frame = CoordinateFrameService.FromWorkPlane(
            new ConstructionWorkPlane("plane-3", "XY", Vector3.Zero, Vector3.UnitZ));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CoordinateFrameService.WorldPointToLocal(new Vector3(float.NaN, 0, 0), frame));
    }

    private static void AssertVectorNear(Vector3 expected, Vector3 actual) =>
        Assert.InRange(Vector3.Distance(expected, actual), 0, 0.0001f);
}
