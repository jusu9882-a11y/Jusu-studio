using System.Numerics;

namespace JUSU.Studio.Core.Geometry;

/// <summary>Triangle mesh data for a built-in modelling primitive.</summary>
public sealed class MeshData
{
    public MeshData(string name, IEnumerable<Vector3> triangleVertices)
    {
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("Mesh name is required.", nameof(name)) : name;
        Vertices = triangleVertices.ToArray();
        if (Vertices.Count == 0 || Vertices.Count % 3 != 0)
            throw new ArgumentException("A triangle mesh must contain complete triangles.", nameof(triangleVertices));
    }

    public string Name { get; }
    public IReadOnlyList<Vector3> Vertices { get; }
}

/// <summary>Creates centered, unit-sized triangle meshes for the modelling workspace.</summary>
public static class PrimitiveFactory
{
    public static MeshData CreateCube()
    {
        var v = new List<Vector3>();
        Face(v, new(-.5f,-.5f,.5f), new(.5f,-.5f,.5f), new(.5f,.5f,.5f), new(-.5f,.5f,.5f));
        Face(v, new(.5f,-.5f,-.5f), new(-.5f,-.5f,-.5f), new(-.5f,.5f,-.5f), new(.5f,.5f,-.5f));
        Face(v, new(-.5f,-.5f,-.5f), new(-.5f,-.5f,.5f), new(-.5f,.5f,.5f), new(-.5f,.5f,-.5f));
        Face(v, new(.5f,-.5f,.5f), new(.5f,-.5f,-.5f), new(.5f,.5f,-.5f), new(.5f,.5f,.5f));
        Face(v, new(-.5f,.5f,.5f), new(.5f,.5f,.5f), new(.5f,.5f,-.5f), new(-.5f,.5f,-.5f));
        Face(v, new(-.5f,-.5f,-.5f), new(.5f,-.5f,-.5f), new(.5f,-.5f,.5f), new(-.5f,-.5f,.5f));
        return new MeshData("Cube", v);
    }

    public static MeshData CreatePlane()
    {
        var v = new List<Vector3>();
        Face(v, new(-.5f,0,-.5f), new(.5f,0,-.5f), new(.5f,0,.5f), new(-.5f,0,.5f));
        return new MeshData("Plane", v);
    }

    public static MeshData CreateUvSphere(int longitudeSegments = 24, int latitudeSegments = 12)
    {
        if (longitudeSegments < 3) throw new ArgumentOutOfRangeException(nameof(longitudeSegments));
        if (latitudeSegments < 2) throw new ArgumentOutOfRangeException(nameof(latitudeSegments));
        var v = new List<Vector3>();
        for (var y = 0; y < latitudeSegments; y++)
        {
            var a0 = -MathF.PI / 2 + MathF.PI * y / latitudeSegments;
            var a1 = -MathF.PI / 2 + MathF.PI * (y + 1) / latitudeSegments;
            for (var x = 0; x < longitudeSegments; x++)
            {
                var b0 = 2 * MathF.PI * x / longitudeSegments;
                var b1 = 2 * MathF.PI * (x + 1) / longitudeSegments;
                var p00 = SpherePoint(a0, b0);
                var p01 = SpherePoint(a0, b1);
                var p10 = SpherePoint(a1, b0);
                var p11 = SpherePoint(a1, b1);
                if (y > 0) v.AddRange([p00, p10, p01]);
                if (y < latitudeSegments - 1) v.AddRange([p01, p10, p11]);
            }
        }
        return new MeshData("Sphere", v);
    }

    public static MeshData CreateCylinder(int segments = 32)
    {
        if (segments < 3) throw new ArgumentOutOfRangeException(nameof(segments));
        var v = new List<Vector3>();
        for (var i = 0; i < segments; i++)
        {
            var a = 2 * MathF.PI * i / segments;
            var b = 2 * MathF.PI * (i + 1) / segments;
            var p0 = new Vector3(.5f * MathF.Cos(a), -.5f, .5f * MathF.Sin(a));
            var p1 = new Vector3(.5f * MathF.Cos(b), -.5f, .5f * MathF.Sin(b));
            var p2 = new Vector3(p1.X, .5f, p1.Z);
            var p3 = new Vector3(p0.X, .5f, p0.Z);
            v.AddRange([p0,p1,p2,p0,p2,p3]);
            v.AddRange([new(0,-.5f,0),p1,p0]);
            v.AddRange([new(0,.5f,0),p3,p2]);
        }
        return new MeshData("Cylinder", v);
    }

    private static Vector3 SpherePoint(float latitude, float longitude)
    {
        var radius = .5f * MathF.Cos(latitude);
        return new Vector3(radius * MathF.Cos(longitude), .5f * MathF.Sin(latitude), radius * MathF.Sin(longitude));
    }

    private static void Face(List<Vector3> v, Vector3 a, Vector3 b, Vector3 c, Vector3 d) =>
        v.AddRange([a,b,c,a,c,d]);
}