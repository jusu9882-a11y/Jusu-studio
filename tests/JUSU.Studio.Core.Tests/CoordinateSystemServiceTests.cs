using System.Numerics;
using JUSU.Studio.Core.Scene;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class CoordinateSystemServiceTests
{
    [Fact]
    public void LocalPositionToWorld_AppliesScaleRotationAndTranslation()
    {
        var transform = new SceneTransform
        {
            Position = new Vector3(10, 2, -3),
            RotationDegrees = new Vector3(0, 90, 0),
            Scale = new Vector3(2, 1, 1)
        };
        var world = CoordinateSystemService.LocalPositionToWorld(Vector3.UnitX, transform);
        AssertVectorNear(new Vector3(10, 2, -5), world);
    }

    [Fact]
    public void WorldPositionToLocal_InvertsObjectTransform()
    {
        var transform = new SceneTransform
        {
            Position = new Vector3(4, -2, 8),
            RotationDegrees = new Vector3(20, 35, 10),
            Scale = new Vector3(2, 3, 0.5f)
        };
        var local = new Vector3(1.5f, -2, 0.25f);
        var world = CoordinateSystemService.LocalPositionToWorld(local, transform);
        AssertVectorNear(local, CoordinateSystemService.WorldPositionToLocal(world, transform));
    }

    [Fact]
    public void DirectionConversion_UsesRotationButNotTranslationOrScale()
    {
        var transform = new SceneTransform
        {
            Position = new Vector3(100, 200, 300),
            RotationDegrees = new Vector3(0, 90, 0),
            Scale = new Vector3(5, 2, 3)
        };
        var world = CoordinateSystemService.LocalDirectionToWorld(Vector3.UnitX, transform);
        AssertVectorNear(new Vector3(0, 0, -1), world);
        AssertVectorNear(Vector3.UnitX, CoordinateSystemService.WorldDirectionToLocal(world, transform));
    }

    [Fact]
    public void ApplyWorldRotation_RotatesAroundSuppliedWorldAxis()
    {
        var transform = new SceneTransform
        {
            RotationDegrees = Vector3.Zero,
            Position = new Vector3(2, 3, 4)
        };
        var rotated = CoordinateSystemService.ApplyWorldRotation(transform, Vector3.UnitZ, 90f);
        var direction = CoordinateSystemService.LocalDirectionToWorld(Vector3.UnitX, rotated);
        AssertVectorNear(Vector3.UnitY, direction);
        Assert.Equal(transform.Position, rotated.Position);
    }

    [Fact]
    public void ApplyWorldRotation_RejectsZeroAxis()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CoordinateSystemService.ApplyWorldRotation(new SceneTransform(), Vector3.Zero, 45f));
    }

    [Fact]
    public void WorldPositionToLocal_RejectsSingularTransform()
    {
        var transform = new SceneTransform { Scale = new Vector3(1, 0, 1) };
        Assert.Throws<ArgumentException>(() => CoordinateSystemService.WorldPositionToLocal(Vector3.One, transform));
    }

    [Fact]
    public void Conversion_RejectsNonFiniteCoordinates()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CoordinateSystemService.LocalPositionToWorld(new Vector3(float.NaN, 0, 0), new SceneTransform()));
    }

    private static void AssertVectorNear(Vector3 expected, Vector3 actual)
    {
        Assert.InRange(Vector3.Distance(expected, actual), 0, 0.0001f);
    }
}
