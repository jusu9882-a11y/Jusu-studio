using System.Numerics;

namespace JUSU.Studio.Core.Scene;

/// <summary>Position, rotation (Euler degrees), and scale for a scene object.</summary>
public sealed record SceneTransform
{
    public Vector3 Position { get; init; } = Vector3.Zero;
    public Vector3 RotationDegrees { get; init; } = Vector3.Zero;
    public Vector3 Scale { get; init; } = Vector3.One;

    public Matrix4x4 ToMatrix()
    {
        var radians = RotationDegrees * (MathF.PI / 180f);
        return Matrix4x4.CreateScale(Scale)
             * Matrix4x4.CreateFromYawPitchRoll(radians.Y, radians.X, radians.Z)
             * Matrix4x4.CreateTranslation(Position);
    }
}
