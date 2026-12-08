using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using System.Text.Json;
using JUSU.Studio.Core.Scene;

namespace JUSU.Studio.Core.Geometry;

/// <summary>Minimal glTF 2.0 binary (.glb) triangle-mesh reader and writer.</summary>
public static class GlbFileService
{
    private const uint Magic = 0x46546C67;
    private const uint JsonChunk = 0x4E4F534A;
    private const uint BinChunk = 0x004E4942;
    private const int MaximumBytes = 256 * 1024 * 1024;
    private const int MaximumTriangles = 2_000_000;

    private sealed record BufferView(int Offset, int Length, int Stride);
    private sealed record Accessor(int View, int Offset, int ComponentType, int Count, string Type);
    private sealed record Primitive(int PositionAccessor, int? IndexAccessor, int Mode);
    private sealed record MeshRecord(string Name, int PositionOffset, int PositionLength,
        int VertexCount, int IndexOffset, int IndexLength, int IndexCount, Vector3 Min, Vector3 Max);

    public static IReadOnlyList<SceneObject> Import(byte[] file, string defaultName)
    {
        if (file.Length < 20 || file.Length > MaximumBytes)
            throw new InvalidDataException("The GLB file has an invalid size.");
        if (ReadUInt(file, 0) != Magic || ReadUInt(file, 4) != 2 || ReadUInt(file, 8) != file.Length)
            throw new InvalidDataException("The file is not a valid glTF 2.0 binary container.");

        byte[]? jsonBytes = null;
        byte[]? binary = null;
        var offset = 12;
        while (offset + 8 <= file.Length)
        {
            var length = checked((int)ReadUInt(file, offset));
            var type = ReadUInt(file, offset + 4);
            offset += 8;
            if (length < 0 || offset + (long)length > file.Length)
                throw new InvalidDataException("The GLB contains an invalid chunk length.");
            if (type == JsonChunk)
            {
                if (jsonBytes is not null) throw new InvalidDataException("The GLB contains duplicate JSON chunks.");
                jsonBytes = file.AsSpan(offset, length).ToArray();
            }
            else if (type == BinChunk)
            {
                if (binary is not null) throw new InvalidDataException("The GLB contains duplicate binary chunks.");
                binary = file.AsSpan(offset, length).ToArray();
            }
            offset += length;
        }
        if (offset != file.Length || jsonBytes is null || binary is null)
            throw new InvalidDataException("The GLB is missing a required JSON or binary chunk.");

        using var document = JsonDocument.Parse(jsonBytes);
        var root = document.RootElement;
        if (!root.TryGetProperty("asset", out var asset) ||
            !asset.TryGetProperty("version", out var version) ||
            version.GetString() is not ("2.0" or "2"))
            throw new InvalidDataException("Only glTF 2.0 assets are supported.");
        if (root.TryGetProperty("buffers", out var buffers) && buffers.GetArrayLength() > 0)
        {
            var buffer = buffers[0];
            if (buffer.TryGetProperty("uri", out _))
                throw new InvalidDataException("External and embedded data-URI buffers are not supported; use a self-contained GLB.");
            if (buffer.GetProperty("byteLength").GetInt32() > binary.Length)
                throw new InvalidDataException("The GLB binary buffer is truncated.");
        }

        var views = root.GetProperty("bufferViews").EnumerateArray().Select(view =>
        {
            if (GetInt(view, "buffer", 0) != 0)
                throw new InvalidDataException("Only the embedded GLB binary buffer is supported.");
            return new BufferView(GetInt(view, "byteOffset", 0), GetInt(view, "byteLength", -1),
                GetInt(view, "byteStride", 0));
        }).ToArray();
        var accessors = root.GetProperty("accessors").EnumerateArray().Select(accessor =>
        {
            if (accessor.TryGetProperty("sparse", out _))
                throw new InvalidDataException("Sparse glTF accessors are not supported yet.");
            return new Accessor(GetInt(accessor, "bufferView", -1), GetInt(accessor, "byteOffset", 0),
                GetInt(accessor, "componentType", -1), GetInt(accessor, "count", -1),
                accessor.TryGetProperty("type", out var type) ? type.GetString() ?? "" : "");
        }).ToArray();

        var meshes = root.GetProperty("meshes").EnumerateArray().Select(mesh =>
        {
            var name = mesh.TryGetProperty("name", out var n) ? n.GetString() ?? "Mesh" : "Mesh";
            var primitives = mesh.GetProperty("primitives").EnumerateArray().Select(primitive =>
            {
                var attributes = primitive.GetProperty("attributes");
                if (!attributes.TryGetProperty("POSITION", out var position))
                    throw new InvalidDataException("A glTF primitive has no POSITION attribute.");
                int? indices = primitive.TryGetProperty("indices", out var index) ? index.GetInt32() : null;
                return new Primitive(position.GetInt32(), indices, GetInt(primitive, "mode", 4));
            }).ToArray();
            return (Name: name, Primitives: primitives);
        }).ToArray();

        var results = new List<SceneObject>();
        var totalTriangles = 0;
        void AddMesh(int meshIndex, Matrix4x4 world, string nodeName)
        {
            if ((uint)meshIndex >= (uint)meshes.Length) throw new InvalidDataException("A glTF node references a missing mesh.");
            var mesh = meshes[meshIndex];
            var primitiveNumber = 0;
            foreach (var primitive in mesh.Primitives)
            {
                primitiveNumber++;
                if (primitive.Mode != 4) continue;
                var positions = ReadPositions(binary, views, accessors, primitive.PositionAccessor);
                var indices = primitive.IndexAccessor is int indexAccessor
                    ? ReadIndices(binary, views, accessors, indexAccessor)
                    : Enumerable.Range(0, positions.Length).Select(i => (uint)i).ToArray();
                if (indices.Length == 0 || indices.Length % 3 != 0)
                    throw new InvalidDataException("A glTF triangle primitive has an invalid index count.");
                totalTriangles += indices.Length / 3;
                if (totalTriangles > MaximumTriangles)
                    throw new InvalidDataException("The GLB contains too many triangles.");
                var triangles = new Vector3[indices.Length];
                for (var i = 0; i < indices.Length; i++)
                {
                    if (indices[i] >= positions.Length) throw new InvalidDataException("A glTF index is outside its POSITION accessor.");
                    triangles[i] = Vector3.Transform(positions[indices[i]], world);
                }
                var name = string.IsNullOrWhiteSpace(nodeName) ? mesh.Name : nodeName;
                if (mesh.Primitives.Length > 1) name += $" · {mesh.Name} {primitiveNumber}";
                results.Add(new SceneObject(name, new MeshData(name, triangles)));
            }
        }

        if (root.TryGetProperty("nodes", out var nodesElement))
        {
            var nodes = nodesElement.EnumerateArray().ToArray();
            var parents = new bool[nodes.Length];
            foreach (var node in nodes)
                if (node.TryGetProperty("children", out var children))
                    foreach (var child in children.EnumerateArray())
                    {
                        var index = child.GetInt32();
                        if ((uint)index >= (uint)nodes.Length) throw new InvalidDataException("A glTF node has an invalid child reference.");
                        parents[index] = true;
                    }
            var roots = new List<int>();
            if (root.TryGetProperty("scenes", out var scenes) && scenes.GetArrayLength() > 0)
            {
                var sceneIndex = GetInt(root, "scene", 0);
                if ((uint)sceneIndex >= (uint)scenes.GetArrayLength()) throw new InvalidDataException("The active glTF scene index is invalid.");
                if (scenes[sceneIndex].TryGetProperty("nodes", out var sceneNodes))
                    roots.AddRange(sceneNodes.EnumerateArray().Select(item => item.GetInt32()));
            }
            if (roots.Count == 0)
                for (var i = 0; i < parents.Length; i++) if (!parents[i]) roots.Add(i);

            var visiting = new HashSet<int>();
            void Visit(int index, Matrix4x4 parentWorld)
            {
                if ((uint)index >= (uint)nodes.Length) throw new InvalidDataException("A glTF scene references an invalid node.");
                if (!visiting.Add(index)) throw new InvalidDataException("The glTF node hierarchy contains a cycle.");
                var node = nodes[index];
                var world = ReadNodeTransform(node) * parentWorld;
                var name = node.TryGetProperty("name", out var nodeName) ? nodeName.GetString() ?? "" : "";
                if (node.TryGetProperty("mesh", out var meshIndex)) AddMesh(meshIndex.GetInt32(), world, name);
                if (node.TryGetProperty("children", out var children))
                    foreach (var child in children.EnumerateArray()) Visit(child.GetInt32(), world);
                visiting.Remove(index);
            }
            foreach (var rootIndex in roots) Visit(rootIndex, Matrix4x4.Identity);
            if (nodes.Length == 0)
                for (var i = 0; i < meshes.Length; i++) AddMesh(i, Matrix4x4.Identity, "");
        }
        else
        {
            for (var i = 0; i < meshes.Length; i++) AddMesh(i, Matrix4x4.Identity, "");
        }

        if (results.Count == 0) throw new InvalidDataException("The GLB contains no supported triangle meshes.");
        return results;
    }

    public static async Task ExportAsync(Stream destination, IReadOnlyList<SceneObject> objects,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(objects);
        if (objects.Count == 0) throw new InvalidDataException("There are no scene objects to export.");
        SceneHierarchyService.Validate(objects);
        var worldMatrices = SceneHierarchyService.GetWorldMatrices(objects);
        var binary = new MemoryStream();
        var records = new List<MeshRecord>();
        using (var writer = new BinaryWriter(binary, Encoding.UTF8, leaveOpen: true))
        {
            foreach (var item in objects)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var vertices = item.Mesh.Vertices.Select(vertex => Vector3.Transform(vertex, worldMatrices[item.Id])).ToArray();
                if (vertices.Length == 0 || vertices.Length % 3 != 0)
                    throw new InvalidDataException("A scene mesh contains invalid triangle data.");
                Align4(writer);
                var positionOffset = checked((int)binary.Position);
                var min = new Vector3(float.PositiveInfinity);
                var max = new Vector3(float.NegativeInfinity);
                foreach (var vertex in vertices)
                {
                    if (!float.IsFinite(vertex.X) || !float.IsFinite(vertex.Y) || !float.IsFinite(vertex.Z))
                        throw new InvalidDataException("A scene mesh contains non-finite coordinates.");
                    writer.Write(vertex.X); writer.Write(vertex.Y); writer.Write(vertex.Z);
                    min = Vector3.Min(min, vertex); max = Vector3.Max(max, vertex);
                }
                var positionLength = checked((int)binary.Position - positionOffset);
                Align4(writer);
                var indexOffset = checked((int)binary.Position);
                for (uint i = 0; i < vertices.Length; i++) writer.Write(i);
                var indexLength = checked((int)binary.Position - indexOffset);
                records.Add(new MeshRecord(item.Name, positionOffset, positionLength, vertices.Length,
                    indexOffset, indexLength, vertices.Length, min, max));
            }
            writer.Flush();
        }
        if (binary.Length > MaximumBytes) throw new InvalidDataException("The exported GLB would exceed 256 MB.");

        using var jsonStream = new MemoryStream();
        using (var json = new Utf8JsonWriter(jsonStream))
        {
            json.WriteStartObject();
            json.WriteStartObject("asset"); json.WriteString("version", "2.0"); json.WriteString("generator", "JUSU Studio"); json.WriteEndObject();
            json.WriteNumber("scene", 0);
            json.WriteStartArray("scenes"); json.WriteStartObject(); json.WriteStartArray("nodes");
            for (var i = 0; i < records.Count; i++) json.WriteNumberValue(i);
            json.WriteEndArray(); json.WriteEndObject(); json.WriteEndArray();
            json.WriteStartArray("nodes");
            for (var i = 0; i < records.Count; i++)
            {
                json.WriteStartObject(); json.WriteString("name", records[i].Name); json.WriteNumber("mesh", i); json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartArray("meshes");
            for (var i = 0; i < records.Count; i++)
            {
                var record = records[i];
                json.WriteStartObject(); json.WriteString("name", record.Name);
                json.WriteStartArray("primitives"); json.WriteStartObject();
                json.WriteStartObject("attributes"); json.WriteNumber("POSITION", i * 2); json.WriteEndObject();
                json.WriteNumber("indices", i * 2 + 1); json.WriteNumber("mode", 4);
                json.WriteEndObject(); json.WriteEndArray(); json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartArray("accessors");
            for (var i = 0; i < records.Count; i++)
            {
                var record = records[i];
                json.WriteStartObject(); json.WriteNumber("bufferView", i * 2);
                json.WriteNumber("componentType", 5126); json.WriteNumber("count", record.VertexCount); json.WriteString("type", "VEC3");
                json.WriteStartArray("min"); json.WriteNumberValue(record.Min.X); json.WriteNumberValue(record.Min.Y); json.WriteNumberValue(record.Min.Z); json.WriteEndArray();
                json.WriteStartArray("max"); json.WriteNumberValue(record.Max.X); json.WriteNumberValue(record.Max.Y); json.WriteNumberValue(record.Max.Z); json.WriteEndArray();
                json.WriteEndObject();
                json.WriteStartObject(); json.WriteNumber("bufferView", i * 2 + 1);
                json.WriteNumber("componentType", 5125); json.WriteNumber("count", record.IndexCount); json.WriteString("type", "SCALAR");
                json.WriteNumber("min", 0); json.WriteNumber("max", record.VertexCount - 1); json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartArray("bufferViews");
            foreach (var record in records)
            {
                json.WriteStartObject(); json.WriteNumber("buffer", 0); json.WriteNumber("byteOffset", record.PositionOffset);
                json.WriteNumber("byteLength", record.PositionLength); json.WriteNumber("target", 34962); json.WriteEndObject();
                json.WriteStartObject(); json.WriteNumber("buffer", 0); json.WriteNumber("byteOffset", record.IndexOffset);
                json.WriteNumber("byteLength", record.IndexLength); json.WriteNumber("target", 34963); json.WriteEndObject();
            }
            json.WriteEndArray();
            json.WriteStartArray("buffers"); json.WriteStartObject(); json.WriteNumber("byteLength", binary.Length); json.WriteEndObject(); json.WriteEndArray();
            json.WriteEndObject();
            json.Flush();
        }

        var jsonBytes = jsonStream.ToArray();
        var jsonPaddedLength = (jsonBytes.Length + 3) & ~3;
        var binaryBytes = binary.ToArray();
        var binaryPaddedLength = (binaryBytes.Length + 3) & ~3;
        var totalLength = checked(12 + 8 + jsonPaddedLength + 8 + binaryPaddedLength);
        if (totalLength > MaximumBytes) throw new InvalidDataException("The exported GLB would exceed 256 MB.");
        using var output = new BinaryWriter(destination, Encoding.UTF8, leaveOpen: true);
        output.Write(Magic); output.Write(2u); output.Write((uint)totalLength);
        output.Write((uint)jsonPaddedLength); output.Write(JsonChunk);
        output.Write(jsonBytes); for (var i = jsonBytes.Length; i < jsonPaddedLength; i++) output.Write((byte)0x20);
        output.Write((uint)binaryPaddedLength); output.Write(BinChunk);
        output.Write(binaryBytes); for (var i = binaryBytes.Length; i < binaryPaddedLength; i++) output.Write((byte)0);
        await destination.FlushAsync(cancellationToken);
    }

    private static Vector3[] ReadPositions(byte[] binary, BufferView[] views, Accessor[] accessors, int accessorIndex)
    {
        var accessor = GetAccessor(views, accessors, accessorIndex);
        if (accessor.ComponentType != 5126 || accessor.Type != "VEC3" || accessor.Count <= 0)
            throw new InvalidDataException("glTF POSITION must be a non-empty float VEC3 accessor.");
        var view = views[accessor.View];
        var stride = view.Stride == 0 ? 12 : view.Stride;
        if (stride < 12) throw new InvalidDataException("The glTF POSITION buffer stride is too small.");
        ValidateAccessorRange(binary, view, accessor, stride, 12);
        var result = new Vector3[accessor.Count];
        for (var i = 0; i < result.Length; i++)
        {
            var start = view.Offset + accessor.Offset + i * stride;
            var span = binary.AsSpan(start, 12);
            result[i] = new Vector3(ReadFloat(span, 0), ReadFloat(span, 4), ReadFloat(span, 8));
            if (!float.IsFinite(result[i].X) || !float.IsFinite(result[i].Y) || !float.IsFinite(result[i].Z))
                throw new InvalidDataException("The GLB contains non-finite vertex coordinates.");
        }
        return result;
    }

    private static uint[] ReadIndices(byte[] binary, BufferView[] views, Accessor[] accessors, int accessorIndex)
    {
        var accessor = GetAccessor(views, accessors, accessorIndex);
        if (accessor.Type != "SCALAR" || accessor.Count <= 0 ||
            accessor.ComponentType is not (5121 or 5123 or 5125))
            throw new InvalidDataException("glTF indices must be unsigned byte, short or int SCALAR values.");
        var componentSize = accessor.ComponentType switch { 5121 => 1, 5123 => 2, _ => 4 };
        var view = views[accessor.View];
        var stride = view.Stride == 0 ? componentSize : view.Stride;
        if (stride < componentSize) throw new InvalidDataException("The glTF index buffer stride is too small.");
        ValidateAccessorRange(binary, view, accessor, stride, componentSize);
        var result = new uint[accessor.Count];
        for (var i = 0; i < result.Length; i++)
        {
            var start = view.Offset + accessor.Offset + i * stride;
            result[i] = componentSize switch
            {
                1 => binary[start],
                2 => BinaryPrimitives.ReadUInt16LittleEndian(binary.AsSpan(start, 2)),
                _ => BinaryPrimitives.ReadUInt32LittleEndian(binary.AsSpan(start, 4))
            };
        }
        return result;
    }

    private static Accessor GetAccessor(BufferView[] views, Accessor[] accessors, int index)
    {
        if ((uint)index >= (uint)accessors.Length) throw new InvalidDataException("A glTF primitive references an invalid accessor.");
        var accessor = accessors[index];
        if ((uint)accessor.View >= (uint)views.Length || accessor.Offset < 0 || accessor.Count < 0)
            throw new InvalidDataException("A glTF accessor references an invalid buffer view.");
        return accessor;
    }

    private static void ValidateAccessorRange(byte[] binary, BufferView view, Accessor accessor, int stride, int elementSize)
    {
        if (view.Offset < 0 || view.Length < 0 || view.Offset + (long)view.Length > binary.Length)
            throw new InvalidDataException("A glTF buffer view is outside the binary chunk.");
        var end = accessor.Count == 0 ? accessor.Offset : accessor.Offset + (long)(accessor.Count - 1) * stride + elementSize;
        if (end > view.Length) throw new InvalidDataException("A glTF accessor exceeds its buffer view.");
    }

    private static Matrix4x4 ReadNodeTransform(JsonElement node)
    {
        if (node.TryGetProperty("matrix", out var matrix))
        {
            var values = matrix.EnumerateArray().Select(item => item.GetSingle()).ToArray();
            if (values.Length != 16 || values.Any(value => !float.IsFinite(value)))
                throw new InvalidDataException("A glTF node has an invalid matrix.");
            return new Matrix4x4(values[0], values[1], values[2], values[3],
                values[4], values[5], values[6], values[7],
                values[8], values[9], values[10], values[11],
                values[12], values[13], values[14], values[15]);
        }
        var translation = ReadVector3(node, "translation", Vector3.Zero);
        var scale = ReadVector3(node, "scale", Vector3.One);
        var rotation = Quaternion.Identity;
        if (node.TryGetProperty("rotation", out var q))
        {
            var values = q.EnumerateArray().Select(item => item.GetSingle()).ToArray();
            if (values.Length != 4) throw new InvalidDataException("A glTF node has an invalid quaternion.");
            rotation = Quaternion.Normalize(new Quaternion(values[0], values[1], values[2], values[3]));
        }
        return Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation) * Matrix4x4.CreateTranslation(translation);
    }

    private static Vector3 ReadVector3(JsonElement node, string name, Vector3 fallback)
    {
        if (!node.TryGetProperty(name, out var value)) return fallback;
        var parts = value.EnumerateArray().Select(item => item.GetSingle()).ToArray();
        if (parts.Length != 3 || parts.Any(part => !float.IsFinite(part)))
            throw new InvalidDataException($"A glTF node has an invalid {name} vector.");
        return new Vector3(parts[0], parts[1], parts[2]);
    }

    private static int GetInt(JsonElement element, string name, int fallback) =>
        element.TryGetProperty(name, out var value) ? value.GetInt32() : fallback;

    private static uint ReadUInt(byte[] data, int offset) =>
        BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset, 4));

    private static float ReadFloat(ReadOnlySpan<byte> data, int offset) =>
        BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offset, 4)));

    private static void Align4(BinaryWriter writer)
    {
        while ((writer.BaseStream.Position & 3) != 0) writer.Write((byte)0);
    }
}
