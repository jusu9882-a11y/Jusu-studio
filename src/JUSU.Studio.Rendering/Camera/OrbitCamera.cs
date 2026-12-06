using System.Numerics;

namespace JUSU.Studio.Rendering.Camera;

/// <summary>Simple orbit-camera state shared by viewport input and rendering.</summary>
public sealed class OrbitCamera
{
    public float Yaw { get; private set; } = 0.65f;
    public float Pitch { get; private set; } = 0.72f;
    public float Distance { get; private set; } = 9f;
    public Vector3 Target { get; private set; } = Vector3.Zero;

    public void Focus(Vector3 position)
    {
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
            throw new ArgumentOutOfRangeException(nameof(position), "Camera target must contain finite coordinates.");
        Target = position;
    }

    public void Fit(Vector3 center, float radius, float aspect)
    {
        if (!float.IsFinite(center.X) || !float.IsFinite(center.Y) || !float.IsFinite(center.Z) ||
            !float.IsFinite(radius) || radius < 0 || !float.IsFinite(aspect) || aspect <= 0)
            throw new ArgumentOutOfRangeException(nameof(radius), "Camera fit values must be finite and valid.");

        Target = center;
        var narrowestHalfExtent = Math.Min(1f, Math.Max(aspect, 0.1f));
        Distance = Math.Clamp(radius + radius * 1.35f / narrowestHalfExtent, 2.5f, 10000f);
    }

    public void Orbit(float deltaX, float deltaY)
    {
        Yaw += deltaX * 0.008f;
        Pitch = Math.Clamp(Pitch + deltaY * 0.008f, 0.12f, 1.48f);
    }

    public void Zoom(float wheelDelta)
    {
        Distance = Math.Clamp(Distance - wheelDelta * 0.65f, 2.5f, 10000f);
    }

    public void Reset()
    {
        Yaw = 0.65f;
        Pitch = 0.72f;
        Distance = 9f;
        Target = Vector3.Zero;
    }
}
