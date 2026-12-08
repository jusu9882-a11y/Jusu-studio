using System.Numerics;

namespace JUSU.Studio.Core.Scene;

/// <summary>Validated physically-inspired surface parameters. Color channels are linear normalized values.</summary>
public sealed record SceneMaterial
{
    public SceneMaterial(Vector3 baseColor, float metallic = 0f, float roughness = 0.65f)
    {
        if (!Finite(baseColor) || baseColor.X < 0 || baseColor.X > 1 ||
            baseColor.Y < 0 || baseColor.Y > 1 || baseColor.Z < 0 || baseColor.Z > 1)
            throw new ArgumentOutOfRangeException(nameof(baseColor), "Material color channels must be finite values from 0 to 1.");
        if (!float.IsFinite(metallic) || metallic < 0 || metallic > 1)
            throw new ArgumentOutOfRangeException(nameof(metallic), "Metallic must be from 0 to 1.");
        if (!float.IsFinite(roughness) || roughness < 0.04f || roughness > 1)
            throw new ArgumentOutOfRangeException(nameof(roughness), "Roughness must be from 0.04 to 1.");
        BaseColor = baseColor;
        Metallic = metallic;
        Roughness = roughness;
    }

    public Vector3 BaseColor { get; }
    public float Metallic { get; }
    public float Roughness { get; }
    public static SceneMaterial Default { get; } = new(new Vector3(0.28f, 0.68f, 0.88f), 0f, 0.65f);
    private static bool Finite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
