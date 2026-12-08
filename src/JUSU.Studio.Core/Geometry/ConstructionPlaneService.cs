using System.Numerics;

namespace JUSU.Studio.Core.Geometry;

public enum ConstructionPlane { XY, XZ, YZ }

public readonly record struct CustomConstructionPlane(Vector3 Origin, Vector3 Normal);

/// <summary>Operations for arbitrary construction planes and ray-based point placement.</summary>
public static class ConstructionPlaneService
{
    public static Vector3 ProjectPoint(Vector3 point, ConstructionPlane plane, float offset = 0f)
    {
        ValidatePoint(point);
        if (!Enum.IsDefined(plane)) throw new ArgumentOutOfRangeException(nameof(plane));
        if (!float.IsFinite(offset)) throw new ArgumentOutOfRangeException(nameof(offset));
        return plane switch
        {
            ConstructionPlane.XY => new Vector3(point.X, point.Y, offset),
            ConstructionPlane.XZ => new Vector3(point.X, offset, point.Z),
            ConstructionPlane.YZ => new Vector3(offset, point.Y, point.Z),
            _ => throw new ArgumentOutOfRangeException(nameof(plane))
        };
    }

    public static Vector3 GetPlaneNormal(ConstructionPlane plane) => plane switch
    {
        ConstructionPlane.XY => Vector3.UnitZ,
        ConstructionPlane.XZ => Vector3.UnitY,
        ConstructionPlane.YZ => Vector3.UnitX,
        _ => throw new ArgumentOutOfRangeException(nameof(plane))
    };

    public static CustomConstructionPlane Create(Vector3 origin, Vector3 normal)
    {
        ValidatePoint(origin);
        ValidatePoint(normal);
        if (normal.LengthSquared() < 1e-12f)
            throw new ArgumentOutOfRangeException(nameof(normal), "Plane normal must not be zero.");
        return new CustomConstructionPlane(origin, Vector3.Normalize(normal));
    }

    public static CustomConstructionPlane CreateFromThreePoints(Vector3 a, Vector3 b, Vector3 c)
    {
        ValidatePoint(a); ValidatePoint(b); ValidatePoint(c);
        var cross = Vector3.Cross(b - a, c - a);
        if (!float.IsFinite(cross.LengthSquared()) || cross.LengthSquared() < 1e-12f)
            throw new ArgumentException("The three points must not be collinear.");
        return Create(a, cross);
    }

    public static Vector3 ProjectPoint(Vector3 point, CustomConstructionPlane plane)
    {
        ValidatePoint(point);
        var normalized = Create(plane.Origin, plane.Normal);
        var signedDistance = Vector3.Dot(point - normalized.Origin, normalized.Normal);
        return point - signedDistance * normalized.Normal;
    }

    public static Vector3 SnapPointToPlaneGrid(Vector3 point, CustomConstructionPlane plane, float increment)
    {
        if (!float.IsFinite(increment) || increment <= 0f)
            throw new ArgumentOutOfRangeException(nameof(increment), "Grid increment must be a positive finite number.");
        var normalized = Create(plane.Origin, plane.Normal);
        var projected = ProjectPoint(point, normalized);
        var reference = MathF.Abs(normalized.Normal.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitY;
        var tangentU = Vector3.Normalize(Vector3.Cross(reference, normalized.Normal));
        var tangentV = Vector3.Normalize(Vector3.Cross(normalized.Normal, tangentU));
        var relative = projected - normalized.Origin;
        var u = Vector3.Dot(relative, tangentU);
        var v = Vector3.Dot(relative, tangentV);
        return normalized.Origin
            + tangentU * GridSnapService.Snap(u, increment)
            + tangentV * GridSnapService.Snap(v, increment);
    }

    public static bool TryIntersectRay(
        Vector3 rayOrigin, Vector3 rayDirection, CustomConstructionPlane plane, out Vector3 intersection)
    {
        ValidatePoint(rayOrigin);
        ValidatePoint(rayDirection);
        var normalized = Create(plane.Origin, plane.Normal);
        var denominator = Vector3.Dot(rayDirection, normalized.Normal);
        if (MathF.Abs(denominator) < 1e-7f)
        {
            intersection = default;
            return false;
        }
        var distance = Vector3.Dot(normalized.Origin - rayOrigin, normalized.Normal) / denominator;
        if (!float.IsFinite(distance) || distance < 0f)
        {
            intersection = default;
            return false;
        }
        intersection = rayOrigin + distance * rayDirection;
        return float.IsFinite(intersection.X) && float.IsFinite(intersection.Y) && float.IsFinite(intersection.Z);
    }

    private static void ValidatePoint(Vector3 point)
    {
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z))
            throw new ArgumentOutOfRangeException(nameof(point), "Coordinates must be finite.");
    }
}
