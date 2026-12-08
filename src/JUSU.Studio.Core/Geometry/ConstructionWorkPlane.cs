using System.Numerics;

namespace JUSU.Studio.Core.Geometry;

/// <summary>A named, persistent work plane available to the scene editor.</summary>
public sealed record ConstructionWorkPlane(
    string Id,
    string Name,
    Vector3 Origin,
    Vector3 Normal,
    bool IsVisible = true)
{
    public CustomConstructionPlane Geometry => ConstructionPlaneService.Create(Origin, Normal);

    public ConstructionWorkPlane Validate()
    {
        if (string.IsNullOrWhiteSpace(Id) || Id.Length > 80)
            throw new ArgumentException("A work plane must have a valid identifier.", nameof(Id));
        if (string.IsNullOrWhiteSpace(Name) || Name.Length > 80)
            throw new ArgumentException("A work plane name must contain 1–80 characters.", nameof(Name));
        var plane = Geometry;
        return this with { Normal = plane.Normal };
    }
}
