using System.Numerics;
using JUSU.Studio.Core.Geometry;
using JUSU.Studio.Core.Scene;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class PrecisionEngineeringServiceTests
{
    [Fact]
    public void SetLocalDimensions_SetsRequestedDimensionsAndPreservesOtherTransformValues()
    {
        var item = new SceneObject("Cube", PrimitiveFactory.CreateCube())
        {
            Transform = new SceneTransform
            {
                Position = new Vector3(2, 3, 4),
                RotationDegrees = new Vector3(10, 20, 30),
                Scale = new Vector3(1, 1, 1)
            }
        };

        var result = PrecisionEngineeringService.SetLocalDimensions(item, new Vector3(20, 30, 40));

        Assert.Equal(new Vector3(20, 30, 40), PrecisionEngineeringService.GetLocalDimensions(
            new SceneObject("Scaled", item.Mesh) { Transform = result }));
        Assert.Equal(item.Transform.Position, result.Position);
        Assert.Equal(item.Transform.RotationDegrees, result.RotationDegrees);
    }

    [Fact]
    public void SetLocalDimensions_RejectsZeroExtentMeshes()
    {
        var plane = new SceneObject("Plane", PrimitiveFactory.CreatePlane());
        Assert.Throws<InvalidOperationException>(() =>
            PrecisionEngineeringService.SetLocalDimensions(plane, new Vector3(10, 10, 1)));
    }

    [Theory]
    [InlineData(EngineeringAxis.X, BoundsAnchor.Maximum, BoundsAnchor.Minimum, 1.5f)]
    [InlineData(EngineeringAxis.Y, BoundsAnchor.Center, BoundsAnchor.Center, 2f)]
    [InlineData(EngineeringAxis.Z, BoundsAnchor.Minimum, BoundsAnchor.Maximum, 2.5f)]
    public void Align_MatchesRequestedBoundsAnchors(
        EngineeringAxis axis, BoundsAnchor movingAnchor, BoundsAnchor referenceAnchor, float expectedPosition)
    {
        var moving = new SceneObject("Moving", PrimitiveFactory.CreateCube());
        var reference = new SceneObject("Reference", PrimitiveFactory.CreateCube())
        {
            Transform = new SceneTransform { Position = axis switch
            {
                EngineeringAxis.X => new Vector3(2, 0, 0),
                EngineeringAxis.Y => new Vector3(0, 2, 0),
                _ => new Vector3(0, 0, 2)
            }}
        };

        var result = PrecisionEngineeringService.Align(moving, reference, axis, movingAnchor, referenceAnchor);
        var coordinate = axis switch
        {
            EngineeringAxis.X => result.Position.X,
            EngineeringAxis.Y => result.Position.Y,
            _ => result.Position.Z
        };
        Assert.Equal(expectedPosition, coordinate, 5);
    }

    [Fact]
    public void Align_RejectsParentedObjectsUntilParentSpaceAlignmentIsSupported()
    {
        var parent = new SceneObject("Parent", PrimitiveFactory.CreateCube());
        var child = new SceneObject("Child", PrimitiveFactory.CreateCube()) { ParentId = parent.Id };
        var reference = new SceneObject("Reference", PrimitiveFactory.CreateCube());

        Assert.Throws<InvalidOperationException>(() =>
            PrecisionEngineeringService.Align(child, reference, EngineeringAxis.X));
    }

    [Fact]
    public void SnapPosition_SnapsPositionAndPreservesRotationAndScale()
    {
        var item = new SceneObject("Cube", PrimitiveFactory.CreateCube())
        {
            Transform = new SceneTransform
            {
                Position = new Vector3(1.2f, -2.7f, 4.9f),
                RotationDegrees = new Vector3(10, 20, 30),
                Scale = new Vector3(2, 3, 4)
            }
        };

        var result = PrecisionEngineeringService.SnapPosition(item, .5f);

        Assert.Equal(new Vector3(1, -2.5f, 5), result.Position);
        Assert.Equal(item.Transform.RotationDegrees, result.RotationDegrees);
        Assert.Equal(item.Transform.Scale, result.Scale);
    }

    [Fact]
    public void SnapPosition_RejectsChildObjects()
    {
        var item = new SceneObject("Child", PrimitiveFactory.CreateCube()) { ParentId = Guid.NewGuid() };
        Assert.Throws<InvalidOperationException>(() => PrecisionEngineeringService.SnapPosition(item, 1));
    }
}
