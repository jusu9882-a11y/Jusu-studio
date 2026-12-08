using System.Numerics;

namespace JUSU.Studio.Core.Scene;

/// <summary>Defines the reference frame used by interactive transform tools.</summary>
public enum TransformSpace
{
    World,
    Local,
    WorkPlane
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

    public static SceneTransform ApplyWorldRotation(SceneTransform transform, Vector3 worldAxis, float degrees)
    {
        ArgumentNullException.ThrowIfNull(transform);
        EnsureFinite(worldAxis, nameof(worldAxis));
        if (!float.IsFinite(degrees) || worldAxis.LengthSquared() < 1e-12f)
            throw new ArgumentOutOfRangeException(nameof(worldAxis), "Rotation axis must be non-zero and angle finite.");
        var radians = transform.RotationDegrees * (MathF.PI / 180f);
        var current = Quaternion.CreateFromYawPitchRoll(radians.Y, radians.X, radians.Z);
        var delta = Quaternion.CreateFromAxisAngle(Vector3.Normalize(worldAxis), degrees * (MathF.PI / 180f));
        var combined = Quaternion.Normalize(delta * current);
        var sinPitch = 2f * (combined.W * combined.X - combined.Z * combined.Y);
        var pitch = MathF.Abs(sinPitch) >= 1f ? MathF.CopySign(MathF.PI / 2f, sinPitch) : MathF.Asin(sinPitch);
        var yaw = MathF.Atan2(2f * (combined.W * combined.Y + combined.X * combined.Z),
            1f - 2f * (combined.X * combined.X + combined.Y * combined.Y));
        var roll = MathF.Atan2(2f * (combined.W * combined.Z + combined.X * combined.Y),
            1f - 2f * (combined.X * combined.X + combined.Z * combined.Z));
        return transform with { RotationDegrees = new Vector3(pitch, yaw, roll) * (180f / MathF.PI) };
    }

    private static void EnsureFinite(Vector3 value, string parameterName)
    {
        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z))
            throw new ArgumentOutOfRangeException(parameterName, "Coordinates must contain finite values.");
    }
}
