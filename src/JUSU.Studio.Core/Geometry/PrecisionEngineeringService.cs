using System.Numerics;
using JUSU.Studio.Core.Scene;

namespace JUSU.Studio.Core.Geometry;

public enum EngineeringAxis { X, Y, Z }
public enum BoundsAnchor { Minimum, Center, Maximum }

/// <summary>Applies explicit dimensions and geometric alignment to scene objects.</summary>
public static class PrecisionEngineeringService
{
    /// <summary>Sets local-space bounding-box dimensions by changing the object's scale.</summary>
    public static SceneTransform SetLocalDimensions(SceneObject sceneObject, Vector3 dimensions)
    {
        ArgumentNullException.ThrowIfNull(sceneObject);
        if (!IsFinite(dimensions) || dimensions.X <= 0f || dimensions.Y <= 0f || dimensions.Z <= 0f)
            throw new ArgumentOutOfRangeException(nameof(dimensions), "Dimensions must be positive finite values.");

        var (minimum, maximum) = GetLocalBounds(sceneObject);
        var current = maximum - minimum;
        if (current.X <= 1e-7f || current.Y <= 1e-7f || current.Z <= 1e-7f)
            throw new InvalidOperationException("Cannot set three-dimensional dimensions on a mesh with a zero-sized axis.");

        var scale = new Vector3(
            sceneObject.Transform.Scale.X * dimensions.X / current.X,
            sceneObject.Transform.Scale.Y * dimensions.Y / current.Y,
            sceneObject.Transform.Scale.Z * dimensions.Z / current.Z);
        if (!IsFinite(scale) || scale.X <= 0f || scale.Y <= 0f || scale.Z <= 0f)
            throw new InvalidOperationException("Requested dimensions produce an unsupported scale.");
        return sceneObject.Transform with { Scale = scale };
    }

    /// <summary>Aligns one world-space axis-aligned-bounds anchor to another object's anchor.</summary>
    public static SceneTransform Align(
        SceneObject moving, SceneObject reference, EngineeringAxis axis,
        BoundsAnchor movingAnchor = BoundsAnchor.Center,
        BoundsAnchor referenceAnchor = BoundsAnchor.Center)
    {
        ArgumentNullException.ThrowIfNull(moving);
        ArgumentNullException.ThrowIfNull(reference);
        if (moving.Id == reference.Id) throw new ArgumentException("An object cannot be aligned to itself.");
        if (moving.ParentId is not null || reference.ParentId is not null)
            throw new InvalidOperationException("Precision alignment currently requires root-level objects.");
        var (movingMin, movingMax) = GetWorldBounds(moving);
        var (referenceMin, referenceMax) = GetWorldBounds(reference);
        var movingValue = AnchorValue(movingMin, movingMax, axis, movingAnchor);
        var referenceValue = AnchorValue(referenceMin, referenceMax, axis, referenceAnchor);
        var delta = referenceValue - movingValue;
        if (!float.IsFinite(delta)) throw new InvalidOperationException("Alignment offset is not finite.");

        var position = moving.Transform.Position;
        position = axis switch
        {
            EngineeringAxis.X => position with { X = position.X + delta },
            EngineeringAxis.Y => position with { Y = position.Y + delta },
            EngineeringAxis.Z => position with { Z = position.Z + delta },
            _ => throw new ArgumentOutOfRangeException(nameof(axis))
        };
        if (!IsFinite(position)) throw new InvalidOperationException("Alignment exceeds the supported coordinate range.");
        return moving.Transform with { Position = position };
    }

    /// <summary>Snaps a root object's world position to a regular grid.</summary>
    public static SceneTransform SnapPosition(SceneObject sceneObject, float increment)
    {
        ArgumentNullException.ThrowIfNull(sceneObject);
        if (sceneObject.ParentId is not null)
            throw new InvalidOperationException("Position snapping currently requires a root-level object.");
        return sceneObject.Transform with
        {
            Position = GridSnapService.Snap(sceneObject.Transform.Position, increment)
        };
    }

    public static Vector3 GetLocalDimensions(SceneObject sceneObject)
    {
        ArgumentNullException.ThrowIfNull(sceneObject);
        var (minimum, maximum) = GetLocalBounds(sceneObject);
        return maximum - minimum;
    }

    private static (Vector3 Minimum, Vector3 Maximum) GetLocalBounds(SceneObject sceneObject)
    {
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        foreach (var vertex in sceneObject.Mesh.Vertices)
        {
            if (!IsFinite(vertex)) throw new InvalidDataException("Mesh contains non-finite coordinates.");
            minimum = Vector3.Min(minimum, vertex);
            maximum = Vector3.Max(maximum, vertex);
        }
        return (minimum, maximum);
    }

    private static (Vector3 Minimum, Vector3 Maximum) GetWorldBounds(SceneObject sceneObject)
    {
        var matrix = sceneObject.Transform.ToMatrix();
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        foreach (var vertex in sceneObject.Mesh.Vertices)
        {
            var world = Vector3.Transform(vertex, matrix);
            if (!IsFinite(world)) throw new InvalidDataException("World mesh contains non-finite coordinates.");
            minimum = Vector3.Min(minimum, world);
            maximum = Vector3.Max(maximum, world);
        }
        return (minimum, maximum);
    }

    private static float AnchorValue(Vector3 minimum, Vector3 maximum, EngineeringAxis axis, BoundsAnchor anchor)
    {
        var min = axis switch { EngineeringAxis.X => minimum.X, EngineeringAxis.Y => minimum.Y, EngineeringAxis.Z => minimum.Z, _ => throw new ArgumentOutOfRangeException(nameof(axis)) };
        var max = axis switch { EngineeringAxis.X => maximum.X, EngineeringAxis.Y => maximum.Y, EngineeringAxis.Z => maximum.Z, _ => throw new ArgumentOutOfRangeException(nameof(axis)) };
        return anchor switch { BoundsAnchor.Minimum => min, BoundsAnchor.Center => (min + max) * .5f, BoundsAnchor.Maximum => max, _ => throw new ArgumentOutOfRangeException(nameof(anchor)) };
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
