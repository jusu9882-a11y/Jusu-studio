using System.Numerics;

namespace JUSU.Studio.Core.Geometry;

/// <summary>Snaps coordinates to a regular, origin-aligned grid.</summary>
public static class GridSnapService
{
    public static float Snap(float value, float increment)
    {
        if (!float.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value), "Coordinate must be finite.");
        ValidateIncrement(increment);

        var snapped = Math.Round((double)value / increment, MidpointRounding.AwayFromZero) * increment;
        if (!double.IsFinite(snapped) || snapped > float.MaxValue || snapped < -float.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(value), "Snapped coordinate is outside the supported range.");
        return (float)snapped;
    }

    public static Vector3 Snap(Vector3 value, float increment) =>
        new(Snap(value.X, increment), Snap(value.Y, increment), Snap(value.Z, increment));

    private static void ValidateIncrement(float increment)
    {
        if (!float.IsFinite(increment) || increment <= 0f)
            throw new ArgumentOutOfRangeException(nameof(increment), "Grid increment must be a positive finite number.");
    }
}
