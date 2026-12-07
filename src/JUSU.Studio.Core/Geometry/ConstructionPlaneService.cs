using System.Numerics;

namespace JUSU.Studio.Core.Geometry;

public enum ConstructionPlane
{
    XY,
    XZ,
    YZ
}

/// <summary>Coordinate operations for the three principal world-aligned construction planes.</summary>
public static class ConstructionPlaneService
{
    public static Vector3 ProjectPoint(Vector3 point, ConstructionPlane plane, float offset = 0f)
    {
        Validate(point, offset, plane);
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

    private static void Validate(Vector3 point, float offset, ConstructionPlane plane)
    {
        if (!Enum.IsDefined(plane)) throw new ArgumentOutOfRangeException(nameof(plane));
        if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z))
            throw new ArgumentOutOfRangeException(nameof(point), "Point coordinates must be finite.");
        if (!float.IsFinite(offset))
            throw new ArgumentOutOfRangeException(nameof(offset), "Plane offset must be finite.");
    }
}
