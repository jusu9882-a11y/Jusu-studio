using System.Numerics;

namespace JUSU.Studio.Core.Scene;

/// <summary>Defines the reference frame used by interactive transform tools.</summary>
public enum TransformSpace
{
    World,
    Local
}

/// <summary>Converts points and directions between an object frame and the project world frame.</summary>
public static class CoordinateSystemService
{
    public static Vector3 LocalPositionToWorld(Vector3 localPosition, SceneTransform transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        EnsureFinite(localPosition, nameof(localPosition));
        var result = Vector3.Transform(localPosition, transform.ToMatrix());
        EnsureFinite(result, nameof(transform));
        return result;
    }

    public static Vector3 WorldPositionToLocal(Vector3 worldPosition, SceneTransform transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        EnsureFinite(worldPosition, nameof(worldPosition));
        if (!Matrix4x4.Invert(transform.ToMatrix(), out var inverse))
            throw new ArgumentException("The object transform is not invertible.", nameof(transform));
        var result = Vector3.Transform(worldPosition, inverse);
        EnsureFinite(result, nameof(transform));
        return result;
    }

    public static Vector3 LocalDirectionToWorld(Vector3 localDirection, SceneTransform transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        EnsureFinite(localDirection, nameof(localDirection));
        var radians = transform.RotationDegrees * (MathF.PI / 180f);
        var rotation = Quaternion.CreateFromYawPitchRoll(radians.Y, radians.X, radians.Z);
        var result = Vector3.Transform(localDirection, rotation);
        EnsureFinite(result, nameof(transform));
        return result;
    }

    public static Vector3 WorldDirectionToLocal(Vector3 worldDirection, SceneTransform transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        EnsureFinite(worldDirection, nameof(worldDirection));
        var radians = transform.RotationDegrees * (MathF.PI / 180f);
        var rotation = Quaternion.CreateFromYawPitchRoll(radians.Y, radians.X, radians.Z);
        var result = Vector3.Transform(worldDirection, Quaternion.Inverse(rotation));
        EnsureFinite(result, nameof(transform));
        return result;
    }

    private static void EnsureFinite(Vector3 value, string parameterName)
    {
        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z))
            throw new ArgumentOutOfRangeException(parameterName, "Coordinates must contain finite values.");
    }
}
