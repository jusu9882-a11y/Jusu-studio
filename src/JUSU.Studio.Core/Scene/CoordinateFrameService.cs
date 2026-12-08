using System.Numerics;
using JUSU.Studio.Core.Geometry;

namespace JUSU.Studio.Core.Scene;

/// <summary>A right-handed orthonormal coordinate frame with a world-space origin.</summary>
public readonly record struct CoordinateFrame3D(Vector3 Origin, Vector3 XAxis, Vector3 YAxis, Vector3 ZAxis);

/// <summary>Creates and converts points and directions in engineering coordinate frames.</summary>
public static class CoordinateFrameService
{
    public static CoordinateFrame3D FromWorkPlane(ConstructionWorkPlane workPlane)
    {
        ArgumentNullException.ThrowIfNull(workPlane);
        var plane = workPlane.Geometry;
        var reference = MathF.Abs(Vector3.Dot(plane.Normal, Vector3.UnitZ)) < 0.9f
            ? Vector3.UnitZ
            : Vector3.UnitY;
        var xAxis = Vector3.Normalize(Vector3.Cross(reference, plane.Normal));
        var yAxis = Vector3.Normalize(Vector3.Cross(plane.Normal, xAxis));
        return new CoordinateFrame3D(plane.Origin, xAxis, yAxis, plane.Normal);
    }

    public static Vector3 LocalPointToWorld(Vector3 localPoint, CoordinateFrame3D frame)
    {
        Validate(localPoint, nameof(localPoint));
        ValidateFrame(frame);
        var world = frame.Origin + frame.XAxis * localPoint.X + frame.YAxis * localPoint.Y + frame.ZAxis * localPoint.Z;
        Validate(world, nameof(frame));
        return world;
    }

    public static Vector3 WorldPointToLocal(Vector3 worldPoint, CoordinateFrame3D frame)
    {
        Validate(worldPoint, nameof(worldPoint));
        ValidateFrame(frame);
        var relative = worldPoint - frame.Origin;
        var local = new Vector3(
            Vector3.Dot(relative, frame.XAxis),
            Vector3.Dot(relative, frame.YAxis),
            Vector3.Dot(relative, frame.ZAxis));
        Validate(local, nameof(worldPoint));
        return local;
    }

    public static Vector3 LocalDirectionToWorld(Vector3 localDirection, CoordinateFrame3D frame)
    {
        Validate(localDirection, nameof(localDirection));
        ValidateFrame(frame);
        var world = frame.XAxis * localDirection.X + frame.YAxis * localDirection.Y + frame.ZAxis * localDirection.Z;
        Validate(world, nameof(frame));
        return world;
    }

    public static Vector3 WorldDirectionToLocal(Vector3 worldDirection, CoordinateFrame3D frame)
    {
        Validate(worldDirection, nameof(worldDirection));
        ValidateFrame(frame);
        var local = new Vector3(
            Vector3.Dot(worldDirection, frame.XAxis),
            Vector3.Dot(worldDirection, frame.YAxis),
            Vector3.Dot(worldDirection, frame.ZAxis));
        Validate(local, nameof(worldDirection));
        return local;
    }

    private static void ValidateFrame(CoordinateFrame3D frame)
    {
        Validate(frame.Origin, nameof(frame));
        Validate(frame.XAxis, nameof(frame));
        Validate(frame.YAxis, nameof(frame));
        Validate(frame.ZAxis, nameof(frame));
        const float tolerance = 1e-4f;
        if (MathF.Abs(frame.XAxis.LengthSquared() - 1f) > tolerance ||
            MathF.Abs(frame.YAxis.LengthSquared() - 1f) > tolerance ||
            MathF.Abs(frame.ZAxis.LengthSquared() - 1f) > tolerance ||
            MathF.Abs(Vector3.Dot(frame.XAxis, frame.YAxis)) > tolerance ||
            MathF.Abs(Vector3.Dot(frame.XAxis, frame.ZAxis)) > tolerance ||
            MathF.Abs(Vector3.Dot(frame.YAxis, frame.ZAxis)) > tolerance ||
            Vector3.Dot(Vector3.Cross(frame.XAxis, frame.YAxis), frame.ZAxis) < 1f - tolerance)
            throw new ArgumentException("Coordinate frame axes must be a right-handed orthonormal basis.", nameof(frame));
    }

    private static void Validate(Vector3 value, string parameterName)
    {
        if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z))
            throw new ArgumentOutOfRangeException(parameterName, "Coordinates must be finite.");
    }
}
