using System.Numerics;

namespace JUSU.Studio.Core.Scene;

/// <summary>Validates scene trees and resolves parent-relative transforms.</summary>
public static class SceneHierarchyService
{
    private const float MatrixTolerance = 1e-4f;

    public static void Validate(IReadOnlyList<SceneObject> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        var byId = new Dictionary<Guid, SceneObject>();
        foreach (var item in objects)
        {
            if (item is null) throw new ArgumentException("A scene hierarchy cannot contain a null object.", nameof(objects));
            if (item.Id == Guid.Empty || !byId.TryAdd(item.Id, item))
                throw new ArgumentException("Scene object identifiers must be non-empty and unique.", nameof(objects));
        }

        foreach (var item in objects)
        {
            if (item.ParentId is { } parentId && (!byId.ContainsKey(parentId) || parentId == item.Id))
                throw new ArgumentException("Every parent reference must identify a different object in the same scene.", nameof(objects));
        }

        var complete = new HashSet<Guid>();
        foreach (var item in objects)
        {
            var path = new HashSet<Guid>();
            var current = item;
            while (true)
            {
                if (complete.Contains(current.Id)) break;
                if (!path.Add(current.Id))
                    throw new ArgumentException("Scene hierarchy cannot contain parent-child cycles.", nameof(objects));
                if (current.ParentId is not { } parentId) break;
                current = byId[parentId];
            }
            complete.UnionWith(path);
        }
    }

    public static IReadOnlySet<Guid> GetDescendantIds(IReadOnlyList<SceneObject> objects, Guid objectId)
    {
        ArgumentNullException.ThrowIfNull(objects);
        Validate(objects);
        if (!objects.Any(item => item.Id == objectId))
            throw new KeyNotFoundException($"Scene object '{objectId}' was not found.");
        var children = objects.Where(item => item.ParentId is not null)
            .GroupBy(item => item.ParentId!.Value)
            .ToDictionary(group => group.Key, group => group.Select(item => item.Id).ToArray());
        var result = new HashSet<Guid>();
        var pending = new Stack<Guid>();
        pending.Push(objectId);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            if (!result.Add(current)) continue;
            if (children.TryGetValue(current, out var descendants))
                foreach (var childId in descendants) pending.Push(childId);
        }
        result.Remove(objectId);
        return result;
    }

    public static IReadOnlySet<Guid> GetEffectivelyHiddenIds(IReadOnlyList<SceneObject> objects) =>
        GetInheritedFlagIds(objects, item => item.IsHidden);

    public static IReadOnlySet<Guid> GetEffectivelyLockedIds(IReadOnlyList<SceneObject> objects) =>
        GetInheritedFlagIds(objects, item => item.IsLocked);

    public static bool IsEffectivelyHidden(IReadOnlyList<SceneObject> objects, Guid objectId) =>
        GetEffectivelyHiddenIds(objects).Contains(objectId);

    public static bool IsEffectivelyLocked(IReadOnlyList<SceneObject> objects, Guid objectId) =>
        GetEffectivelyLockedIds(objects).Contains(objectId);

    private static IReadOnlySet<Guid> GetInheritedFlagIds(
        IReadOnlyList<SceneObject> objects, Func<SceneObject, bool> predicate)
    {
        ArgumentNullException.ThrowIfNull(objects);
        Validate(objects);
        var byId = objects.ToDictionary(item => item.Id);
        var cache = new Dictionary<Guid, bool>();
        bool Resolve(SceneObject item)
        {
            if (cache.TryGetValue(item.Id, out var inherited)) return inherited;
            inherited = predicate(item) || item.ParentId is { } parentId && Resolve(byId[parentId]);
            cache[item.Id] = inherited;
            return inherited;
        }
        foreach (var item in objects) Resolve(item);
        return cache.Where(pair => pair.Value).Select(pair => pair.Key).ToHashSet();
    }

    public static Matrix4x4 GetWorldMatrix(IReadOnlyList<SceneObject> objects, Guid objectId)
    {
        ArgumentNullException.ThrowIfNull(objects);
        Validate(objects);
        var byId = objects.ToDictionary(item => item.Id);
        if (!byId.TryGetValue(objectId, out var item))
            throw new KeyNotFoundException($"Scene object '{objectId}' was not found.");
        return ResolveWorldMatrix(item, byId);
    }

    public static IReadOnlyDictionary<Guid, Matrix4x4> GetWorldMatrices(IReadOnlyList<SceneObject> objects)
    {
        ArgumentNullException.ThrowIfNull(objects);
        Validate(objects);
        var byId = objects.ToDictionary(item => item.Id);
        var resolved = new Dictionary<Guid, Matrix4x4>();
        foreach (var item in objects) Resolve(item);
        return resolved;

        Matrix4x4 Resolve(SceneObject item)
        {
            if (resolved.TryGetValue(item.Id, out var matrix)) return matrix;
            matrix = item.ParentId is { } parentId
                ? item.Transform.ToMatrix() * Resolve(byId[parentId])
                : item.Transform.ToMatrix();
            resolved.Add(item.Id, matrix);
            return matrix;
        }
    }

    public static Vector3 GetWorldPosition(IReadOnlyList<SceneObject> objects, Guid objectId) =>
        Vector3.Transform(Vector3.Zero, GetWorldMatrix(objects, objectId));

    public static SceneTransform GetWorldTransform(IReadOnlyList<SceneObject> objects, Guid objectId) =>
        DecomposeTransform(GetWorldMatrix(objects, objectId));

    public static void SetWorldTransform(IReadOnlyList<SceneObject> objects, Guid objectId, SceneTransform worldTransform)
    {
        ArgumentNullException.ThrowIfNull(worldTransform);
        Validate(objects);
        var item = objects.FirstOrDefault(candidate => candidate.Id == objectId)
            ?? throw new KeyNotFoundException($"Scene object '{objectId}' was not found.");
        if (item.ParentId is not { } parentId)
        {
            item.Transform = worldTransform;
            return;
        }
        var parentWorld = GetWorldMatrix(objects, parentId);
        if (!Matrix4x4.Invert(parentWorld, out var inverseParent))
            throw new InvalidOperationException("The parent has a singular world transform.");
        item.Transform = DecomposeTransform(worldTransform.ToMatrix() * inverseParent);
    }

    private static SceneTransform DecomposeTransform(Matrix4x4 matrix)
    {
        if (!Matrix4x4.Decompose(matrix, out var scale, out var rotation, out var translation) ||
            !IsFinite(scale) || !IsFinite(translation) ||
            !float.IsFinite(rotation.X) || !float.IsFinite(rotation.Y) ||
            !float.IsFinite(rotation.Z) || !float.IsFinite(rotation.W) ||
            scale.X <= 0 || scale.Y <= 0 || scale.Z <= 0)
            throw new InvalidOperationException("The world transform cannot be represented by position, rotation and positive scale.");
        var result = new SceneTransform
        {
            Position = translation,
            RotationDegrees = ToEulerDegrees(Quaternion.Normalize(rotation)),
            Scale = scale
        };
        if (!NearlyEqual(matrix, result.ToMatrix()))
            throw new InvalidOperationException("The parent transform introduces shear that this scene transform cannot represent.");
        return result;
    }

    /// <summary>Changes an object's parent, preserving its world pose when representable.</summary>
    public static void SetParent(
        IReadOnlyList<SceneObject> objects,
        Guid childId,
        Guid? parentId,
        bool preserveWorldTransform = true)
    {
        ArgumentNullException.ThrowIfNull(objects);
        Validate(objects);
        var byId = objects.ToDictionary(item => item.Id);
        if (!byId.TryGetValue(childId, out var child))
            throw new KeyNotFoundException($"Child object '{childId}' was not found.");
        if (parentId is { } requestedParent && !byId.ContainsKey(requestedParent))
            throw new KeyNotFoundException($"Parent object '{requestedParent}' was not found.");
        if (parentId == childId)
            throw new InvalidOperationException("An object cannot be its own parent.");

        var cursor = parentId;
        while (cursor is { } currentId)
        {
            if (currentId == childId)
                throw new InvalidOperationException("Reparenting would create a scene hierarchy cycle.");
            cursor = byId[currentId].ParentId;
        }

        SceneTransform? replacement = null;
        if (preserveWorldTransform)
        {
            var oldWorld = ResolveWorldMatrix(child, byId);
            var parentWorld = parentId is { } p ? ResolveWorldMatrix(byId[p], byId) : Matrix4x4.Identity;
            if (!Matrix4x4.Invert(parentWorld, out var inverseParent))
                throw new InvalidOperationException("The requested parent has a singular world transform.");
            var newLocal = oldWorld * inverseParent;
            if (!Matrix4x4.Decompose(newLocal, out var scale, out var rotation, out var translation))
                throw new InvalidOperationException("The reparent operation cannot represent the resulting transform.");
            if (scale.X <= 0 || scale.Y <= 0 || scale.Z <= 0 ||
                !IsFinite(scale) || !IsFinite(translation) ||
                !float.IsFinite(rotation.X) || !float.IsFinite(rotation.Y) ||
                !float.IsFinite(rotation.Z) || !float.IsFinite(rotation.W))
                throw new InvalidOperationException("The reparent operation produced an invalid transform.");

            var euler = ToEulerDegrees(Quaternion.Normalize(rotation));
            replacement = new SceneTransform { Position = translation, RotationDegrees = euler, Scale = scale };
            if (!NearlyEqual(newLocal, replacement.ToMatrix()))
                throw new InvalidOperationException("The parent transform introduces shear that this scene transform cannot represent.");
        }

        child.ParentId = parentId;
        if (replacement is not null) child.Transform = replacement;
        Validate(objects);
    }

    private static Matrix4x4 ResolveWorldMatrix(SceneObject item, IReadOnlyDictionary<Guid, SceneObject> byId)
    {
        var local = item.Transform.ToMatrix();
        return item.ParentId is { } parentId
            ? local * ResolveWorldMatrix(byId[parentId], byId)
            : local;
    }

    private static Vector3 ToEulerDegrees(Quaternion q)
    {
        var sinPitch = 2f * (q.W * q.X - q.Z * q.Y);
        var pitch = MathF.Abs(sinPitch) >= 1f
            ? MathF.CopySign(MathF.PI / 2f, sinPitch)
            : MathF.Asin(sinPitch);
        var roll = MathF.Atan2(2f * (q.W * q.Z + q.X * q.Y),
            1f - 2f * (q.X * q.X + q.Z * q.Z));
        var yaw = MathF.Atan2(2f * (q.W * q.Y + q.X * q.Z),
            1f - 2f * (q.X * q.X + q.Y * q.Y));
        const float degrees = 180f / MathF.PI;
        return new Vector3(pitch * degrees, yaw * degrees, roll * degrees);
    }

    private static bool NearlyEqual(Matrix4x4 a, Matrix4x4 b)
    {
        var av = new[] { a.M11,a.M12,a.M13,a.M14,a.M21,a.M22,a.M23,a.M24,
            a.M31,a.M32,a.M33,a.M34,a.M41,a.M42,a.M43,a.M44 };
        var bv = new[] { b.M11,b.M12,b.M13,b.M14,b.M21,b.M22,b.M23,b.M24,
            b.M31,b.M32,b.M33,b.M34,b.M41,b.M42,b.M43,b.M44 };
        for (var i = 0; i < av.Length; i++)
            if (MathF.Abs(av[i] - bv[i]) > MatrixTolerance) return false;
        return true;
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
