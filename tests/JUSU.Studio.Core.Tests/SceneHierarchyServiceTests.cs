using System.Numerics;
using JUSU.Studio.Core.Geometry;
using JUSU.Studio.Core.Scene;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class SceneHierarchyServiceTests
{
    [Fact]
    public void WorldMatrix_CombinesChildAndParentTransforms()
    {
        var parent = CreateObject("Parent", new Vector3(10, 0, 0));
        var child = CreateObject("Child", new Vector3(2, 0, 0));
        child.ParentId = parent.Id;

        var world = SceneHierarchyService.GetWorldPosition([parent, child], child.Id);

        AssertVectorNear(new Vector3(12, 0, 0), world);
    }

    [Fact]
    public void ParentMovement_ChangesChildWorldPositionWithoutChangingLocalTransform()
    {
        var parent = CreateObject("Parent", new Vector3(10, 0, 0));
        var child = CreateObject("Child", new Vector3(2, 0, 0));
        child.ParentId = parent.Id;
        var localBefore = child.Transform;

        parent.Transform = parent.Transform with { Position = new Vector3(20, 0, 0) };

        AssertVectorNear(new Vector3(22, 0, 0), SceneHierarchyService.GetWorldPosition([parent, child], child.Id));
        Assert.Equal(localBefore, child.Transform);
    }

    [Fact]
    public void SetParent_PreservesWorldPositionAndRotation()
    {
        var parent = CreateObject("Parent", new Vector3(10, 0, 0));
        parent.Transform = parent.Transform with { RotationDegrees = new Vector3(10, 25, 15), Scale = new Vector3(1.5f, 1.5f, 1.5f) };
        var child = CreateObject("Child", new Vector3(3, 4, 5));
        child.Transform = child.Transform with { RotationDegrees = new Vector3(5, 10, 20) };
        var before = SceneHierarchyService.GetWorldMatrix([parent, child], child.Id);

        SceneHierarchyService.SetParent([parent, child], child.Id, parent.Id);

        var after = SceneHierarchyService.GetWorldMatrix([parent, child], child.Id);
        AssertMatrixNear(before, after);
        Assert.Equal(parent.Id, child.ParentId);
    }

    [Fact]
    public void SetWorldTransform_ConvertsWorldPoseToParentRelativePose()
    {
        var parent = CreateObject("Parent", new Vector3(10, 0, 0));
        var child = CreateObject("Child", new Vector3(2, 0, 0));
        child.ParentId = parent.Id;
        var desired = new SceneTransform
        {
            Position = new Vector3(20, 5, 3),
            RotationDegrees = new Vector3(10, 20, 30),
            Scale = new Vector3(1.2f, 1.2f, 1.2f)
        };

        SceneHierarchyService.SetWorldTransform([parent, child], child.Id, desired);

        AssertMatrixNear(desired.ToMatrix(),
            SceneHierarchyService.GetWorldMatrix([parent, child], child.Id));
    }

    [Fact]
    public void SetParent_UnparentingPreservesWorldTransform()
    {
        var parent = CreateObject("Parent", new Vector3(10, 0, 0));
        var child = CreateObject("Child", new Vector3(3, 4, 5));
        child.ParentId = parent.Id;
        var before = SceneHierarchyService.GetWorldMatrix([parent, child], child.Id);

        SceneHierarchyService.SetParent([parent, child], child.Id, null);

        AssertMatrixNear(before, child.Transform.ToMatrix());
        Assert.Null(child.ParentId);
    }

    [Fact]
    public void SetParent_RejectsCycleWithoutChangingParent()
    {
        var root = CreateObject("Root", Vector3.Zero);
        var child = CreateObject("Child", Vector3.UnitX);
        child.ParentId = root.Id;

        Assert.Throws<InvalidOperationException>(() =>
            SceneHierarchyService.SetParent([root, child], root.Id, child.Id));
        Assert.Null(root.ParentId);
        Assert.Equal(root.Id, child.ParentId);
    }

    [Fact]
    public void Validate_RejectsMissingParent()
    {
        var child = CreateObject("Child", Vector3.Zero);
        child.ParentId = Guid.NewGuid();
        Assert.Throws<ArgumentException>(() => SceneHierarchyService.Validate([child]));
    }

    [Fact]
    public void Validate_RejectsParentCycle()
    {
        var first = CreateObject("First", Vector3.Zero);
        var second = CreateObject("Second", Vector3.One);
        first.ParentId = second.Id;
        second.ParentId = first.Id;
        Assert.Throws<ArgumentException>(() => SceneHierarchyService.Validate([first, second]));
    }

    [Fact]
    public void DescendantIds_ReturnsEveryNestedChild()
    {
        var root = CreateObject("Root", Vector3.Zero);
        var child = CreateObject("Child", Vector3.One);
        child.ParentId = root.Id;
        var grandchild = CreateObject("Grandchild", Vector3.One);
        grandchild.ParentId = child.Id;

        var descendants = SceneHierarchyService.GetDescendantIds([root, child, grandchild], root.Id);

        Assert.Equal(new HashSet<Guid> { child.Id, grandchild.Id }, descendants);
    }

    [Fact]
    public void HiddenAndLockedState_IsInheritedFromAncestors()
    {
        var root = CreateObject("Root", Vector3.Zero);
        root.IsHidden = true;
        root.IsLocked = true;
        var child = CreateObject("Child", Vector3.One);
        child.ParentId = root.Id;

        Assert.True(SceneHierarchyService.IsEffectivelyHidden([root, child], child.Id));
        Assert.True(SceneHierarchyService.IsEffectivelyLocked([root, child], child.Id));
    }

    [Fact]
    public void SetParent_RejectsUnrepresentableShearWithoutChangingParent()
    {
        var parent = CreateObject("Parent", Vector3.Zero);
        parent.Transform = parent.Transform with { Scale = new Vector3(2, 1, 1), RotationDegrees = new Vector3(0, 0, 45) };
        var child = CreateObject("Child", Vector3.One);
        child.Transform = child.Transform with { RotationDegrees = new Vector3(0, 0, 90) };
        var oldTransform = child.Transform;

        var result = Record.Exception(() => SceneHierarchyService.SetParent([parent, child], child.Id, parent.Id));
        Assert.Null(child.ParentId);
        Assert.Equal(oldTransform, child.Transform);
        Assert.True(result is null or InvalidOperationException);
    }

    private static SceneObject CreateObject(string name, Vector3 position) =>
        new(name, new MeshData(name, [Vector3.Zero, Vector3.UnitX, Vector3.UnitY]))
        {
            Transform = new SceneTransform { Position = position }
        };

    private static void AssertVectorNear(Vector3 expected, Vector3 actual) =>
        Assert.InRange(Vector3.Distance(expected, actual), 0, 0.0001f);

    private static void AssertMatrixNear(Matrix4x4 expected, Matrix4x4 actual)
    {
        var e = new[] { expected.M11,expected.M12,expected.M13,expected.M14,expected.M21,expected.M22,expected.M23,expected.M24,
            expected.M31,expected.M32,expected.M33,expected.M34,expected.M41,expected.M42,expected.M43,expected.M44 };
        var a = new[] { actual.M11,actual.M12,actual.M13,actual.M14,actual.M21,actual.M22,actual.M23,actual.M24,
            actual.M31,actual.M32,actual.M33,actual.M34,actual.M41,actual.M42,actual.M43,actual.M44 };
        for (var i = 0; i < e.Length; i++) Assert.InRange(MathF.Abs(e[i] - a[i]), 0, 0.0002f);
    }
}
