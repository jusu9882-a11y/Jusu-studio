using System.Numerics;
using JUSU.Studio.Core.Geometry;

namespace JUSU.Studio.Core.Scene;

/// <summary>Builds a tightly sized interleaved GPU vertex buffer for visible scene meshes.</summary>
public static class SceneMeshBufferBuilder
{
    public const int FloatsPerVertex = 11;
    private static readonly Vector3 SelectionColor = new(1f, 0.48f, 0.12f);

    public static float[] Build(
        IReadOnlyList<SceneObject> objects,
        IReadOnlySet<int>? selectedObjectIndices = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        SceneHierarchyService.Validate(objects);

        var worldMatrices = SceneHierarchyService.GetWorldMatrices(objects);
        var hiddenIds = SceneHierarchyService.GetEffectivelyHiddenIds(objects);
        long visibleVertexCount = 0;
        for (var i = 0; i < objects.Count; i++)
        {
            var item = objects[i] ?? throw new ArgumentException("A scene cannot contain null objects.", nameof(objects));
            if (hiddenIds.Contains(item.Id)) continue;
            if (item.Mesh.Vertices.Count % 3 != 0)
                throw new InvalidDataException("A scene mesh must contain complete triangles.");
            visibleVertexCount += item.Mesh.Vertices.Count;
            if (visibleVertexCount > int.MaxValue / FloatsPerVertex)
                throw new InvalidOperationException("The visible scene is too large to fit in a GPU vertex buffer.");
        }

        var data = new float[checked((int)visibleVertexCount * FloatsPerVertex)];
        var offset = 0;
        for (var i = 0; i < objects.Count; i++)
        {
            var item = objects[i];
            if (hiddenIds.Contains(item.Id)) continue;
            var matrix = worldMatrices[item.Id];
            var color = item.Material.BaseColor;
            if (selectedObjectIndices?.Contains(i) == true)
                color = Vector3.Lerp(color, SelectionColor, 0.42f);

            for (var vertexIndex = 0; vertexIndex < item.Mesh.Vertices.Count; vertexIndex += 3)
            {
                var a = Vector3.Transform(item.Mesh.Vertices[vertexIndex], matrix);
                var b = Vector3.Transform(item.Mesh.Vertices[vertexIndex + 1], matrix);
                var c = Vector3.Transform(item.Mesh.Vertices[vertexIndex + 2], matrix);
                var cross = Vector3.Cross(b - a, c - a);
                var normal = cross.LengthSquared() > 1e-20f ? Vector3.Normalize(cross) : Vector3.UnitY;
                WriteVertex(data, ref offset, a, normal, color, item.Material);
                WriteVertex(data, ref offset, b, normal, color, item.Material);
                WriteVertex(data, ref offset, c, normal, color, item.Material);
            }
        }

        return data;
    }

    private static void WriteVertex(
        float[] destination,
        ref int offset,
        Vector3 position,
        Vector3 normal,
        Vector3 color,
        SceneMaterial material)
    {
        destination[offset++] = position.X;
        destination[offset++] = position.Y;
        destination[offset++] = position.Z;
        destination[offset++] = color.X;
        destination[offset++] = color.Y;
        destination[offset++] = color.Z;
        destination[offset++] = normal.X;
        destination[offset++] = normal.Y;
        destination[offset++] = normal.Z;
        destination[offset++] = material.Metallic;
        destination[offset++] = material.Roughness;
    }
}
