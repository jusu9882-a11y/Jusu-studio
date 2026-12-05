using System.Numerics;

namespace JUSU.Studio.Core.Geometry;

/// <summary>Triangle mesh data for a built-in modelling primitive.</summary>
public sealed class MeshData
{
    public MeshData(string name, IEnumerable<Vector3> triangleVertices)
    {
        Name = string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("Mesh name is required.", nameof(name)) : name;
        Vertices = triangleVertices.ToArray();
        if (Vertices.Length == 0 || Vertices.Length % 3 != 0)
            throw new ArgumentException("A triangle mesh must contain complete triangles.", nameof(triangleVertices));
    }

    public string Name { get; }
    public IReadOnlyList<Vector3> Vertices { get; }
}

/// <summary>Creates editable, centered primitive meshes with unit dimensions.</summary>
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

    private static void Face(List<Vector3> v, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
    {
        v.AddRange([a,b,c,a,c,d]);
    }
}