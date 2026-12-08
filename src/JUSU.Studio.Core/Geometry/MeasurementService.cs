using System.Numerics;
using JUSU.Studio.Core.Scene;

namespace JUSU.Studio.Core.Geometry;

public enum MeasurementUnit
{
    Millimeter,
    Centimeter,
    Meter,
    Inch,
    Foot
}

public sealed record MeshMeasurement(
    Vector3 Minimum,
    Vector3 Maximum,
    Vector3 Center,
    Vector3 Dimensions,
    float BoundingBoxDiagonal,
    int VertexCount);


public sealed record MeshPhysicalMeasurement(
    double SurfaceArea,
    double? EnclosedVolume,
    bool IsClosedSolid);

/// <summary>Calculates world-space measurements from transformed mesh vertices.</summary>
public static class MeasurementService
{
    public static MeshMeasurement Measure(SceneObject sceneObject)
    {
        ArgumentNullException.ThrowIfNull(sceneObject);
        return MeasureWithMatrix(sceneObject, sceneObject.Transform.ToMatrix());
    }

    public static MeshMeasurement Measure(IReadOnlyList<SceneObject> sceneObjects, Guid objectId)
    {
        ArgumentNullException.ThrowIfNull(sceneObjects);
        var sceneObject = sceneObjects.FirstOrDefault(item => item.Id == objectId)
            ?? throw new KeyNotFoundException($"Scene object '{objectId}' was not found.");
        var matrix = SceneHierarchyService.GetWorldMatrix(sceneObjects, objectId);
        return MeasureWithMatrix(sceneObject, matrix);
    }

    private static MeshMeasurement MeasureWithMatrix(SceneObject sceneObject, Matrix4x4 matrix)
    {
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        var count = 0;
        foreach (var vertex in sceneObject.Mesh.Vertices)
        {
            var world = Vector3.Transform(vertex, matrix);
            if (!IsFinite(world))
                throw new InvalidDataException("Cannot measure a mesh containing non-finite world coordinates.");
            minimum = Vector3.Min(minimum, world);
            maximum = Vector3.Max(maximum, world);
            count++;
        }
        if (count == 0) throw new InvalidDataException("Cannot measure an empty mesh.");
        var dimensions = maximum - minimum;
        return new MeshMeasurement(minimum, maximum, (minimum + maximum) * 0.5f,
            dimensions, dimensions.Length(), count);
    }

    /// <summary>
    /// Measures triangle surface area in squared scene units and, only for a validated
    /// closed consistently wound solid, enclosed volume in cubed scene units.
    /// </summary>
    public static MeshPhysicalMeasurement MeasurePhysicalProperties(SceneObject sceneObject)
    {
        ArgumentNullException.ThrowIfNull(sceneObject);
        return MeasurePhysicalProperties([sceneObject], sceneObject.Id);
    }

    public static MeshPhysicalMeasurement MeasurePhysicalProperties(
        IReadOnlyList<SceneObject> sceneObjects, Guid objectId)
    {
        ArgumentNullException.ThrowIfNull(sceneObjects);
        var sceneObject = sceneObjects.FirstOrDefault(item => item.Id == objectId)
            ?? throw new KeyNotFoundException($"Scene object '{objectId}' was not found.");
        var matrix = SceneHierarchyService.GetWorldMatrix(sceneObjects, objectId);
        var worldVertices = sceneObject.Mesh.Vertices.Select(vertex => Vector3.Transform(vertex, matrix)).ToArray();
        if (worldVertices.Length == 0 || worldVertices.Length % 3 != 0)
            throw new InvalidDataException("Physical properties require a non-empty triangle mesh.");
        if (worldVertices.Any(vertex => !IsFinite(vertex)))
            throw new InvalidDataException("Cannot measure physical properties for non-finite world coordinates.");

        double surfaceArea = 0;
        double signedVolume = 0;
        for (var offset = 0; offset < worldVertices.Length; offset += 3)
        {
            var a = worldVertices[offset];
            var b = worldVertices[offset + 1];
            var c = worldVertices[offset + 2];
            surfaceArea += Vector3.Cross(b - a, c - a).Length() * 0.5d;
            signedVolume += Vector3.Dot(a, Vector3.Cross(b, c)) / 6d;
        }

        if (!double.IsFinite(surfaceArea) || !double.IsFinite(signedVolume))
            throw new InvalidDataException("Physical property calculation exceeded the supported numeric range.");

        var worldMesh = new MeshData(sceneObject.Mesh.Name, worldVertices);
        var validation = MeshValidationService.Analyze(worldMesh);
        var isClosedSolid = validation.IsClosedSolidCandidate;
        return new MeshPhysicalMeasurement(
            surfaceArea,
            isClosedSolid ? Math.Abs(signedVolume) : null,
            isClosedSolid);
    }

    public static double ConvertArea(double value, MeasurementUnit from, MeasurementUnit to)
    {
        if (!double.IsFinite(value) || value < 0)
            throw new ArgumentOutOfRangeException(nameof(value), "Area must be finite and non-negative.");
        var factor = Convert(1f, from, to);
        var converted = value * factor * factor;
        if (!double.IsFinite(converted))
            throw new ArgumentOutOfRangeException(nameof(value), "Converted area exceeds the supported numeric range.");
        return converted;
    }

    public static double ConvertVolume(double value, MeasurementUnit from, MeasurementUnit to)
    {
        if (!double.IsFinite(value) || value < 0)
            throw new ArgumentOutOfRangeException(nameof(value), "Volume must be finite and non-negative.");
        var factor = Convert(1f, from, to);
        var converted = value * factor * factor * factor;
        if (!double.IsFinite(converted))
            throw new ArgumentOutOfRangeException(nameof(value), "Converted volume exceeds the supported numeric range.");
        return converted;
    }

    public static float Distance(Vector3 first, Vector3 second)
    {
        if (!IsFinite(first) || !IsFinite(second))
            throw new ArgumentException("Measurement points must contain finite coordinates.");
        return Vector3.Distance(first, second);
    }

    /// <summary>Finds the nearest forward intersection between a ray and a triangle.</summary>
    public static bool TryIntersectRayTriangle(
        Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c, out float distance)
    {
        distance = 0f;
        if (!IsFinite(origin) || !IsFinite(direction) || !IsFinite(a) || !IsFinite(b) || !IsFinite(c))
            return false;

        const float epsilon = 1e-7f;
        var edge1 = b - a;
        var edge2 = c - a;
        var p = Vector3.Cross(direction, edge2);
        var determinant = Vector3.Dot(edge1, p);
        if (MathF.Abs(determinant) < epsilon)
            return false;

        var inverseDeterminant = 1f / determinant;
        var fromA = origin - a;
        var u = Vector3.Dot(fromA, p) * inverseDeterminant;
        if (u < 0f || u > 1f)
            return false;

        var q = Vector3.Cross(fromA, edge1);
        var v = Vector3.Dot(direction, q) * inverseDeterminant;
        if (v < 0f || u + v > 1f)
            return false;

        distance = Vector3.Dot(edge2, q) * inverseDeterminant;
        return distance > epsilon && float.IsFinite(distance);
    }

    public static float Convert(float value, MeasurementUnit from, MeasurementUnit to)
    {
        if (!float.IsFinite(value))
            throw new ArgumentOutOfRangeException(nameof(value), "Measurement must be finite.");
        var millimeters = value * MillimetersPerUnit(from);
        return millimeters / MillimetersPerUnit(to);
    }

    private static float MillimetersPerUnit(MeasurementUnit unit) => unit switch
    {
        MeasurementUnit.Millimeter => 1f,
        MeasurementUnit.Centimeter => 10f,
        MeasurementUnit.Meter => 1000f,
        MeasurementUnit.Inch => 25.4f,
        MeasurementUnit.Foot => 304.8f,
        _ => throw new ArgumentOutOfRangeException(nameof(unit))
    };

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
