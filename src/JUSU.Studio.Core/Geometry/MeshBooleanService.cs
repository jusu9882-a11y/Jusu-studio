using System.Numerics;

namespace JUSU.Studio.Core.Geometry;

/// <summary>Boolean CSG operations for closed, consistently wound triangle meshes.</summary>
public static class MeshBooleanService
{
    private const float Epsilon = 1e-5f;

    public static MeshData Union(MeshData left, MeshData right) =>
        Apply(left, right, BooleanOperation.Union);

    public static MeshData Subtract(MeshData left, MeshData right) =>
        Apply(left, right, BooleanOperation.Subtract);

    public static MeshData Intersect(MeshData left, MeshData right) =>
        Apply(left, right, BooleanOperation.Intersect);

    private static MeshData Apply(MeshData left, MeshData right, BooleanOperation operation)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);
        ValidateSolid(left, nameof(left));
        ValidateSolid(right, nameof(right));

        var a = new Node(ToPolygons(left));
        var b = new Node(ToPolygons(right));
        switch (operation)
        {
            case BooleanOperation.Union:
                a.ClipTo(b);
                b.ClipTo(a);
                b.Invert();
                b.ClipTo(a);
                b.Invert();
                a.Build(b.AllPolygons());
                break;
            case BooleanOperation.Subtract:
                a.Invert();
                a.ClipTo(b);
                b.ClipTo(a);
                b.Invert();
                b.ClipTo(a);
                b.Invert();
                a.Build(b.AllPolygons());
                a.Invert();
                break;
            case BooleanOperation.Intersect:
                a.Invert();
                b.ClipTo(a);
                b.Invert();
                a.ClipTo(b);
                b.ClipTo(a);
                a.Build(b.AllPolygons());
                a.Invert();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(operation));
        }

        var vertices = new List<Vector3>();
        foreach (var polygon in a.AllPolygons())
        {
            if (polygon.Vertices.Count < 3) continue;
            for (var i = 1; i < polygon.Vertices.Count - 1; i++)
            {
                var p0 = polygon.Vertices[0];
                var p1 = polygon.Vertices[i];
                var p2 = polygon.Vertices[i + 1];
                if (Vector3.Cross(p1 - p0, p2 - p0).LengthSquared() <= Epsilon * Epsilon)
                    continue;
                vertices.AddRange([p0, p1, p2]);
            }
        }

        if (vertices.Count == 0)
            throw new InvalidOperationException("The Boolean operation produced an empty mesh.");
        return new MeshData($"{left.Name} {operation} {right.Name}", vertices);
    }

    private static void ValidateSolid(MeshData mesh, string parameter)
    {
        if (mesh.Vertices.Count < 12 || mesh.Vertices.Count % 3 != 0)
            throw new ArgumentException("Boolean operations require a closed triangle solid.", parameter);
        foreach (var point in mesh.Vertices)
            if (!Finite(point))
                throw new ArgumentException("Boolean operations require finite vertex coordinates.", parameter);

        var edges = new Dictionary<EdgeKey, (int Count, int Direction)>();
        for (var i = 0; i < mesh.Vertices.Count; i += 3)
        {
            var a = mesh.Vertices[i];
            var b = mesh.Vertices[i + 1];
            var c = mesh.Vertices[i + 2];
            var cross = Vector3.Cross(b - a, c - a);
            if (!Finite(cross) || cross.LengthSquared() <= Epsilon * Epsilon)
                throw new ArgumentException("Boolean operations do not accept degenerate triangles.", parameter);
            AddEdge(edges, a, b);
            AddEdge(edges, b, c);
            AddEdge(edges, c, a);
        }

        if (edges.Values.Any(edge => edge.Count != 2 || edge.Direction != 0))
            throw new ArgumentException("Boolean operations require a closed, consistently wound manifold mesh with shared edge coordinates.", parameter);
    }

    private static void AddEdge(Dictionary<EdgeKey, (int Count, int Direction)> edges, Vector3 a, Vector3 b)
    {
        var key = EdgeKey.Create(a, b, out var direction);
        var existing = edges.GetValueOrDefault(key);
        edges[key] = (existing.Count + 1, existing.Direction + direction);
    }

    private static List<Polygon> ToPolygons(MeshData mesh)
    {
        var result = new List<Polygon>(mesh.Vertices.Count / 3);
        for (var i = 0; i < mesh.Vertices.Count; i += 3)
            result.Add(new Polygon([mesh.Vertices[i], mesh.Vertices[i + 1], mesh.Vertices[i + 2]]));
        return result;
    }

    private static bool Finite(Vector3 p) =>
        float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z);

    private enum BooleanOperation { Union, Subtract, Intersect }

    private readonly record struct EdgeKey(Vector3 A, Vector3 B)
    {
        public static EdgeKey Create(Vector3 a, Vector3 b, out int direction)
        {
            if (Compare(a, b) <= 0) { direction = 1; return new(a, b); }
            direction = -1;
            return new(b, a);
        }

        private static int Compare(Vector3 a, Vector3 b)
        {
            var x = a.X.CompareTo(b.X);
            if (x != 0) return x;
            var y = a.Y.CompareTo(b.Y);
            return y != 0 ? y : a.Z.CompareTo(b.Z);
        }
    }

    private sealed class Plane
    {
        public Plane(Vector3 normal, float w) { Normal = normal; W = w; }
        public Vector3 Normal { get; private set; }
        public float W { get; private set; }

        public Plane Clone() => new(Normal, W);

        public void Flip() { Normal = -Normal; W = -W; }

        public void Split(Polygon polygon, List<Polygon> coplanarFront, List<Polygon> coplanarBack,
            List<Polygon> front, List<Polygon> back)
        {
            const int Coplanar = 0, Front = 1, Back = 2, Spanning = 3;
            var polygonType = 0;
            var types = new int[polygon.Vertices.Count];
            for (var i = 0; i < polygon.Vertices.Count; i++)
            {
                var t = Vector3.Dot(Normal, polygon.Vertices[i]) - W;
                var type = t < -Epsilon ? Back : t > Epsilon ? Front : Coplanar;
                polygonType |= type;
                types[i] = type;
            }

            switch (polygonType)
            {
                case Coplanar:
                    (Vector3.Dot(Normal, polygon.Plane.Normal) > 0 ? coplanarFront : coplanarBack).Add(polygon);
                    break;
                case Front: front.Add(polygon); break;
                case Back: back.Add(polygon); break;
                case Spanning:
                    var f = new List<Vector3>();
                    var b = new List<Vector3>();
                    for (var i = 0; i < polygon.Vertices.Count; i++)
                    {
                        var j = (i + 1) % polygon.Vertices.Count;
                        var ti = types[i]; var tj = types[j];
                        var vi = polygon.Vertices[i]; var vj = polygon.Vertices[j];
                        if (ti != Back) f.Add(vi);
                        if (ti != Front) b.Add(vi);
                        if ((ti | tj) == Spanning)
                        {
                            var direction = vj - vi;
                            var denominator = Vector3.Dot(Normal, direction);
                            if (MathF.Abs(denominator) <= 1e-12f) continue;
                            var t = (W - Vector3.Dot(Normal, vi)) / denominator;
                            var v = vi + direction * t;
                            f.Add(v); b.Add(v);
                        }
                    }
                    if (f.Count >= 3) front.Add(new Polygon(f));
                    if (b.Count >= 3) back.Add(new Polygon(b));
                    break;
            }
        }
    }

    private sealed class Polygon
    {
        public Polygon(List<Vector3> vertices)
        {
            Vertices = vertices;
            var normal = Vector3.Cross(vertices[1] - vertices[0], vertices[2] - vertices[0]);
            if (normal.LengthSquared() <= 1e-20f) throw new ArgumentException("Degenerate polygon.");
            Plane = new Plane(Vector3.Normalize(normal), Vector3.Dot(Vector3.Normalize(normal), vertices[0]));
        }
        public List<Vector3> Vertices { get; }
        public Plane Plane { get; }
        public Polygon Clone() => new([.. Vertices]);
        public void Flip() { Vertices.Reverse(); Plane.Flip(); }
    }

    private sealed class Node
    {
        private Plane? _plane;
        private List<Polygon> _polygons = [];
        private Node? _front;
        private Node? _back;

        public Node(IEnumerable<Polygon>? polygons = null)
        {
            if (polygons is not null) Build(polygons);
        }

        public Node Clone()
        {
            var node = new Node { _plane = _plane?.Clone(), _polygons = _polygons.Select(p => p.Clone()).ToList() };
            node._front = _front?.Clone();
            node._back = _back?.Clone();
            return node;
        }

        public void Invert()
        {
            foreach (var polygon in _polygons) polygon.Flip();
            _plane?.Flip();
            _front?.Invert(); _back?.Invert();
            (_front, _back) = (_back, _front);
        }

        public List<Polygon> ClipPolygons(List<Polygon> polygons)
        {
            if (_plane is null) return [.. polygons];
            var front = new List<Polygon>();
            var back = new List<Polygon>();
            foreach (var polygon in polygons)
                _plane.Split(polygon, front, back, front, back);
            if (_front is not null) front = _front.ClipPolygons(front);
            if (_back is not null) back = _back.ClipPolygons(back);
            else back.Clear();
            front.AddRange(back);
            return front;
        }

        public void ClipTo(Node other)
        {
            _polygons = other.ClipPolygons(_polygons);
            _front?.ClipTo(other); _back?.ClipTo(other);
        }

        public List<Polygon> AllPolygons()
        {
            var result = _polygons.Select(p => p.Clone()).ToList();
            if (_front is not null) result.AddRange(_front.AllPolygons());
            if (_back is not null) result.AddRange(_back.AllPolygons());
            return result;
        }

        public void Build(IEnumerable<Polygon> polygons)
        {
            var input = polygons.ToList();
            if (input.Count == 0) return;
            _plane ??= input[0].Plane.Clone();
            var front = new List<Polygon>();
            var back = new List<Polygon>();
            foreach (var polygon in input)
                _plane.Split(polygon, _polygons, _polygons, front, back);
            if (front.Count > 0) { _front ??= new Node(); _front.Build(front); }
            if (back.Count > 0) { _back ??= new Node(); _back.Build(back); }
        }
    }
}
