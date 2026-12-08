using Avalonia;
using Avalonia.Input;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Silk.NET.OpenGL;
using JUSU.Studio.Core.Geometry;
using JUSU.Studio.Core.Scene;
using JUSU.Studio.Slicer.Slicing;
using System.Numerics;
using JUSU.Studio.Rendering.Camera;

namespace JUSU.Studio.App.Controls;

/// <summary>
/// Avalonia-hosted Silk.NET OpenGL viewport. OpenGL calls are restricted to
/// Avalonia's context lifecycle callbacks; pointer input only updates camera state.
/// </summary>
public sealed class GlViewportControl : OpenGlControlBase
{
    private GL? _gl;
    private uint _program;
    private uint _vao;
    private uint _vbo;
    private uint _meshVbo;
    private uint _meshVao;
    private uint _gizmoVao;
    private uint _gizmoVbo;
    private int _meshVertexCount;
    private float[]? _pendingMesh;
    private readonly List<SceneObject> _sceneObjects = [];
    private readonly List<ConstructionWorkPlane> _workPlanes = [];
    private string? _activeWorkPlaneId;
    private readonly Stack<EditorState> _undo = new();
    private readonly Stack<EditorState> _redo = new();
    private int _selectedObjectIndex = -1;
    private readonly HashSet<int> _selectedObjectIndices = [];
    private readonly HashSet<string> _collapsedGroups = new(StringComparer.Ordinal);
    private readonly HashSet<Guid> _collapsedHierarchyObjects = [];
    private Point _pointerDown;
    private bool _pointerMoved;
    private bool _distanceMeasureMode;
    private CustomConstructionPlane? _constructionPlacementPlane;
    private Vector3? _constructionPreviewPoint;
    public bool IsConstructionPlacementMode => _constructionPlacementPlane.HasValue;
    private readonly List<Vector3> _distanceMeasurementPoints = [];
    public IReadOnlyList<string> ObjectNames => _sceneObjects.Select(item => item.Name).ToArray();
    public IReadOnlyList<SceneObject> SceneObjects => _sceneObjects.ToArray();
    public IReadOnlyList<ConstructionWorkPlane> WorkPlanes => _workPlanes.ToArray();
    public string? ActiveWorkPlaneId => _activeWorkPlaneId;
    public ConstructionWorkPlane? ActiveWorkPlane => _workPlanes.FirstOrDefault(item => item.Id == _activeWorkPlaneId);
    public MeasurementUnit SceneUnit { get; private set; } = MeasurementUnit.Millimeter;
    public bool GridSnappingEnabled { get; set; }
    private float _gridSnapIncrement = 1f;
    public float GridSnapIncrement
    {
        get => _gridSnapIncrement;
        set
        {
            if (!float.IsFinite(value) || value <= 0f)
                throw new ArgumentOutOfRangeException(nameof(value), "Grid snap increment must be a positive finite number.");
            _gridSnapIncrement = value;
        }
    }

    public bool AlignSelectionToConstructionPlane(ConstructionPlane plane, float offset)
    {
        if (!Enum.IsDefined(plane)) throw new ArgumentOutOfRangeException(nameof(plane));
        if (!float.IsFinite(offset)) throw new ArgumentOutOfRangeException(nameof(offset));
        var indices = _selectedObjectIndices.OrderBy(index => index).ToArray();
        if (indices.Length == 0 || indices.Any(index => index < 0 || index >= _sceneObjects.Count || SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[index].Id)))
            return false;

        var worldTransforms = indices.ToDictionary(index => index,
            index => SceneHierarchyService.GetWorldTransform(_sceneObjects, _sceneObjects[index].Id));
        var projected = indices.Select(index =>
            (Index: index, Transform: worldTransforms[index] with
            {
                Position = ConstructionPlaneService.ProjectPoint(worldTransforms[index].Position, plane, offset)
            })).ToArray();
        if (projected.All(item => item.Transform.Position == worldTransforms[item.Index].Position))
            return true;

        SaveUndoState();
        foreach (var item in projected)
            SceneHierarchyService.SetWorldTransform(_sceneObjects, _sceneObjects[item.Index].Id, item.Transform);
        RebuildSceneMesh();
        return true;
    }

    public bool AlignSelectionToCustomPlane(CustomConstructionPlane plane)
    {
        var normalized = ConstructionPlaneService.Create(plane.Origin, plane.Normal);
        var indices = _selectedObjectIndices.OrderBy(index => index).ToArray();
        if (indices.Length == 0 || indices.Any(index => index < 0 || index >= _sceneObjects.Count || SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[index].Id)))
            return false;
        var worldTransforms = indices.ToDictionary(index => index,
            index => SceneHierarchyService.GetWorldTransform(_sceneObjects, _sceneObjects[index].Id));
        var projected = indices.Select(index =>
            (Index: index, Transform: worldTransforms[index] with
            {
                Position = ConstructionPlaneService.ProjectPoint(worldTransforms[index].Position, normalized)
            })).ToArray();
        if (projected.All(item => item.Transform.Position == worldTransforms[item.Index].Position)) return true;
        SaveUndoState();
        foreach (var item in projected)
            SceneHierarchyService.SetWorldTransform(_sceneObjects, _sceneObjects[item.Index].Id, item.Transform);
        RebuildSceneMesh();
        return true;
    }

    public bool PlaceSelectionOrigin(Vector3 target)
    {
        if (!float.IsFinite(target.X) || !float.IsFinite(target.Y) || !float.IsFinite(target.Z))
            throw new ArgumentOutOfRangeException(nameof(target), "Placement coordinates must be finite.");
        var indices = _selectedObjectIndices.OrderBy(index => index).ToArray();
        if (indices.Length == 0 || indices.Any(index => index < 0 || index >= _sceneObjects.Count || SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[index].Id)))
            return false;
        var anchorIndex = indices[0];
        var worldTransforms = indices.ToDictionary(index => index,
            index => SceneHierarchyService.GetWorldTransform(_sceneObjects, _sceneObjects[index].Id));
        var delta = target - worldTransforms[anchorIndex].Position;
        if (delta == Vector3.Zero) return true;
        var topLevel = FilterTopLevelTransformTargets(indices);
        SaveUndoState();
        foreach (var index in topLevel)
            SceneHierarchyService.SetWorldTransform(_sceneObjects, _sceneObjects[index].Id,
                worldTransforms[index] with { Position = worldTransforms[index].Position + delta });
        RebuildSceneMesh();
        return true;
    }

    public void ChangeSceneUnit(MeasurementUnit newUnit)
    {
        if (!Enum.IsDefined(newUnit)) throw new ArgumentOutOfRangeException(nameof(newUnit));
        if (newUnit == SceneUnit) return;
        var factor = MeasurementService.Convert(1f, SceneUnit, newUnit);
        SaveUndoState();
        foreach (var item in _sceneObjects)
        {
            var convertedVertices = item.Mesh.Vertices.Select(vertex => vertex * factor).ToArray();
            item.Mesh = new MeshData(item.Mesh.Name, convertedVertices);
            item.Transform = item.Transform with { Position = item.Transform.Position * factor };
        }
        SceneUnit = newUnit;
        _distanceMeasurementPoints.Clear();
        DistanceMeasurementChanged?.Invoke(this, EventArgs.Empty);
        RebuildSceneMesh();
        _camera.Reset();
        FrameAll();
    }
    public IReadOnlyList<string> HierarchyRows
    {
        get
        {
            var rows = new List<string>();
            var children = _sceneObjects.Where(item => item.ParentId is not null)
                .GroupBy(item => item.ParentId!.Value).ToDictionary(group => group.Key, group => group.ToArray());
            foreach (var root in _sceneObjects.Where(item => item.ParentId is null))
                Append(root, 0);
            return rows;

            void Append(SceneObject item, int depth)
            {
                var hasChildren = children.TryGetValue(item.Id, out var descendants) && descendants.Length > 0;
                var collapsed = _collapsedHierarchyObjects.Contains(item.Id);
                var groupLabel = string.IsNullOrWhiteSpace(item.GroupName) ? string.Empty : $"  [{item.GroupName}]";
                rows.Add($"{new string(' ', depth * 3)}{(hasChildren ? (collapsed ? "▸" : "▾") : "•")} {item.Name}{groupLabel}");
                if (hasChildren && !collapsed)
                    foreach (var child in descendants!) Append(child, depth + 1);
            }
        }
    }
    public IReadOnlyList<int> HierarchyRowObjectIndices
    {
        get
        {
            var rows = new List<int>();
            var children = _sceneObjects.Select((item, index) => (item, index))
                .Where(pair => pair.item.ParentId is not null)
                .GroupBy(pair => pair.item.ParentId!.Value)
                .ToDictionary(group => group.Key, group => group.ToArray());
            foreach (var root in _sceneObjects.Select((item, index) => (item, index)).Where(pair => pair.item.ParentId is null))
                Append(root.item, root.index);
            return rows;

            void Append(SceneObject item, int index)
            {
                rows.Add(index);
                if (!_collapsedHierarchyObjects.Contains(item.Id) && children.TryGetValue(item.Id, out var descendants))
                    foreach (var child in descendants) Append(child.item, child.index);
            }
        }
    }
    public IReadOnlyList<string?> HierarchyRowGroupNames => Enumerable.Repeat<string?>(null, HierarchyRows.Count).ToArray();
    public bool ToggleSelectedHierarchyBranch()
    {
        if (!HasSelection) return false;
        var selected = _sceneObjects[_selectedObjectIndex];
        if (!_sceneObjects.Any(item => item.ParentId == selected.Id)) return false;
        if (!_collapsedHierarchyObjects.Add(selected.Id)) _collapsedHierarchyObjects.Remove(selected.Id);
        SceneChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public string? SelectedParentName => HasSelection && _sceneObjects[_selectedObjectIndex].ParentId is { } parentId
        ? _sceneObjects.FirstOrDefault(item => item.Id == parentId)?.Name
        : null;
    public IReadOnlyList<string> ParentObjectNames => _sceneObjects
        .Where(item => !HasSelection || item.Id != _sceneObjects[_selectedObjectIndex].Id)
        .Select(item => item.Name).ToArray();

    public bool SetSelectedParent(Guid? parentId)
    {
        if (!HasSelection || _selectedObjectIndices.Count != 1 || SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[_selectedObjectIndex].Id))
            return false;
        var child = _sceneObjects[_selectedObjectIndex];
        if (child.ParentId == parentId) return true;
        if (parentId is { } targetId)
        {
            var parent = _sceneObjects.FirstOrDefault(item => item.Id == targetId);
            if (parent is null) return false;
            if (SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, parent.Id)) return false;
        }
        var preview = _sceneObjects.Select(item => new SceneObject(item.Name, item.Mesh, item.Id)
        {
            ParentId = item.ParentId,
            Transform = item.Transform,
            GroupName = item.GroupName,
            IsHidden = item.IsHidden,
            IsLocked = item.IsLocked,
            Material = item.Material
        }).ToList();
        try
        {
            SceneHierarchyService.SetParent(preview, child.Id, parentId, preserveWorldTransform: true);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
        SaveUndoState();
        SceneHierarchyService.SetParent(_sceneObjects, child.Id, parentId, preserveWorldTransform: true);
        RebuildSceneMesh();
        return true;
    }

    public bool ToggleGroupCollapsed(string groupName)
    {
        if (!_sceneObjects.Any(item => string.Equals(item.GroupName, groupName, StringComparison.Ordinal)))
            return false;
        if (!_collapsedGroups.Add(groupName)) _collapsedGroups.Remove(groupName);
        SceneChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }
    public bool IsDistanceMeasureMode => _distanceMeasureMode;
    public IReadOnlyList<Vector3> DistanceMeasurementPoints => _distanceMeasurementPoints.ToArray();
    public event EventHandler? DistanceMeasurementChanged;
    public event Action<Vector3>? ConstructionPointPlaced;

    public void SetConstructionPlacementMode(CustomConstructionPlane? plane)
    {
        _constructionPlacementPlane = plane is null
            ? null
            : ConstructionPlaneService.Create(plane.Value.Origin, plane.Value.Normal);
        _constructionPreviewPoint = null;
        RequestNextFrameRendering();
    }

    public ConstructionWorkPlane CreateWorkPlane(string name, Vector3 origin, Vector3 normal)
    {
        var plane = new ConstructionWorkPlane(Guid.NewGuid().ToString("N"), name, origin, normal).Validate();
        if (_workPlanes.Count >= 64) throw new InvalidOperationException("A project can contain at most 64 work planes.");
        if (_workPlanes.Any(item => string.Equals(item.Name, plane.Name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("A work plane with that name already exists.", nameof(name));
        SaveUndoState();
        _workPlanes.Add(plane);
        _activeWorkPlaneId ??= plane.Id;
        SceneChanged?.Invoke(this, EventArgs.Empty);
        RequestNextFrameRendering();
        return plane;
    }

    public bool RenameWorkPlane(string id, string name)
    {
        var index = _workPlanes.FindIndex(item => item.Id == id);
        if (index < 0) return false;
        if (string.IsNullOrWhiteSpace(name) || name.Length > 80)
            throw new ArgumentException("A work plane name must contain 1–80 characters.", nameof(name));
        if (_workPlanes.Where((_, i) => i != index).Any(item =>
            string.Equals(item.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("A work plane with that name already exists.", nameof(name));
        SaveUndoState();
        _workPlanes[index] = _workPlanes[index] with { Name = name.Trim() };
        SceneChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool SetWorkPlaneVisibility(string id, bool visible)
    {
        var index = _workPlanes.FindIndex(item => item.Id == id);
        if (index < 0) return false;
        if (_workPlanes[index].IsVisible == visible) return true;
        SaveUndoState();
        _workPlanes[index] = _workPlanes[index] with { IsVisible = visible };
        if (!visible && _activeWorkPlaneId == id)
            _activeWorkPlaneId = _workPlanes.FirstOrDefault(item => item.IsVisible)?.Id;
        if (!visible && _constructionPlacementPlane is not null)
            _constructionPlacementPlane = ActiveWorkPlane?.Geometry;
        _constructionPreviewPoint = null;
        SceneChanged?.Invoke(this, EventArgs.Empty);
        RequestNextFrameRendering();
        return true;
    }

    public bool ActivateWorkPlane(string id)
    {
        var plane = _workPlanes.FirstOrDefault(item => item.Id == id);
        if (plane is null) return false;
        if (!plane.IsVisible) throw new InvalidOperationException("Show a hidden work plane before activating it.");
        if (_activeWorkPlaneId == id) return true;
        SaveUndoState();
        _activeWorkPlaneId = id;
        _constructionPreviewPoint = null;
        SceneChanged?.Invoke(this, EventArgs.Empty);
        RequestNextFrameRendering();
        return true;
    }

    public bool DeleteWorkPlane(string id)
    {
        var index = _workPlanes.FindIndex(item => item.Id == id);
        if (index < 0) return false;
        SaveUndoState();
        _workPlanes.RemoveAt(index);
        if (_activeWorkPlaneId == id)
            _activeWorkPlaneId = _workPlanes.FirstOrDefault(item => item.IsVisible)?.Id;
        _constructionPreviewPoint = null;
        if (_constructionPlacementPlane is not null)
            _constructionPlacementPlane = ActiveWorkPlane?.Geometry;
        SceneChanged?.Invoke(this, EventArgs.Empty);
        RequestNextFrameRendering();
        return true;
    }

    public void SetDistanceMeasureMode(bool enabled)
    {
        _distanceMeasureMode = enabled;
        _distanceMeasurementPoints.Clear();
        DistanceMeasurementChanged?.Invoke(this, EventArgs.Empty);
        RequestNextFrameRendering();
    }

    public int ObjectCount => _sceneObjects.Count;
    public int VertexCount => _sceneObjects.Sum(item => item.Mesh.Vertices.Count);
    public int TriangleCount => VertexCount / 3;
    public int SelectedObjectIndex => _selectedObjectIndex;
    public IReadOnlyCollection<int> SelectedObjectIndices => _selectedObjectIndices.OrderBy(index => index).ToArray();
    public int SelectionCount => _selectedObjectIndices.Count;
    public string? SelectedGroupName => HasSelection ? _sceneObjects[_selectedObjectIndex].GroupName : null;
    public string? SelectedObjectName => HasSelection ? _sceneObjects[_selectedObjectIndex].Name : null;
    public bool SelectedGroupIsHidden => HasSelection && !string.IsNullOrWhiteSpace(SelectedGroupName) && _sceneObjects.Where(item => item.GroupName == SelectedGroupName).All(item => item.IsHidden);
    public bool SelectedGroupIsLocked => HasSelection && !string.IsNullOrWhiteSpace(SelectedGroupName) && _sceneObjects.Where(item => item.GroupName == SelectedGroupName).All(item => SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, item.Id));
    public SceneTransform? SelectedTransform => HasSelection ? _sceneObjects[_selectedObjectIndex].Transform : null;
    public Guid? SelectedObjectId => HasSelection ? _sceneObjects[_selectedObjectIndex].Id : null;
    public event EventHandler? SceneChanged;
    private int _yawLocation;
    private int _pitchLocation;
    private int _distanceLocation;
    private int _targetLocation;
    private int _aspectLocation;
    private bool _dragging;
    private Point _lastPointer;
    private int _gizmoAxis = -1;
    private string _gizmoMode = "Move";
    private TransformSpace _transformSpace = TransformSpace.World;
    public TransformSpace CurrentTransformSpace => _transformSpace;
    private SceneTransform _gizmoStartTransform = new();
    private float _gizmoStartAngle;
    private Vector2 _gizmoScreenDirection;
    private float _gizmoWorldPerPixel;
    private Point _gizmoStartPointer;
    private Vector3 _gizmoStartPosition;
    private Dictionary<int, SceneTransform> _gizmoStartTransforms = [];
    private Dictionary<int, SceneTransform> _gizmoStartWorldTransforms = [];
    private readonly OrbitCamera _camera = new();

    private sealed record ObjectState(Guid Id, Guid? ParentId, string Name, string? GroupName, bool IsHidden, bool IsLocked, MeshData Mesh, SceneMaterial Material, SceneTransform Transform);
    private sealed record EditorState(ObjectState[] Objects, int SelectedIndex, int[] SelectedIndices, string[] CollapsedGroups, Guid[] CollapsedHierarchyObjects, MeasurementUnit SceneUnit, ConstructionWorkPlane[] WorkPlanes, string? ActiveWorkPlaneId);

    private static readonly float[] GridVertices = BuildGridVertices();

    private const string VertexShader = """
        #version 330 core
        layout (location = 0) in vec3 aPosition;
        layout (location = 1) in vec3 aColor;
        layout (location = 2) in vec3 aNormal;
        layout (location = 3) in vec2 aMaterial;
        uniform float uYaw;
        uniform float uPitch;
        uniform float uDistance;
        uniform vec3 uTarget;
        uniform float uAspect;
        out vec3 vColor;
        out vec3 vNormal;
        out vec2 vMaterial;
        void main()
        {
            vec3 relative = aPosition - uTarget;
            float cy = cos(uYaw);
            float sy = sin(uYaw);
            float cp = cos(uPitch);
            float sp = sin(uPitch);
            vec3 yawed = vec3(relative.x * cy - relative.z * sy,
                              relative.y,
                              relative.x * sy + relative.z * cy);
            vec3 rotated = vec3(yawed.x,
                                yawed.y * cp - yawed.z * sp,
                                yawed.y * sp + yawed.z * cp);
            float depth = rotated.z + uDistance;
            float safeDepth = max(depth, 0.1);
            gl_Position = vec4(rotated.x / (uAspect * safeDepth),
                               rotated.y / safeDepth,
                               (safeDepth - 0.1) / 40.0 * 2.0 - 1.0,
                               1.0);
            vColor = aColor;
            vNormal = aNormal;
            vMaterial = aMaterial;
        }
        """;

    private const string FragmentShader = """
        #version 330 core
        in vec3 vColor;
        in vec3 vNormal;
        in vec2 vMaterial;
        out vec4 FragColor;
        void main()
        {
            vec3 normal = dot(vNormal, vNormal) > 1e-8 ? normalize(vNormal) : vec3(0.0, 1.0, 0.0);
            float diffuse = max(dot(normal, normalize(vec3(-0.45, 0.8, 0.55))), 0.0);
            float roughness = clamp(vMaterial.y, 0.04, 1.0);
            float metallic = clamp(vMaterial.x, 0.0, 1.0);
            float shininess = mix(96.0, 4.0, roughness);
            float specular = pow(max(dot(normal, normalize(vec3(-0.45, 0.8, 0.55))), 0.0), shininess);
            vec3 lit = vColor * (0.24 + diffuse * (1.0 - metallic * 0.45))
                     + vec3(0.35 + metallic * 0.55) * specular * (1.0 - roughness * 0.75);
            FragColor = vec4(lit, 1.0);
        }
        """;

    protected override void OnOpenGlInit(GlInterface gl)
    {
        _gl = GL.GetApi(gl.GetProcAddress);
        _gl.Enable(EnableCap.DepthTest);
        _program = CreateProgram(_gl, VertexShader, FragmentShader);
        _vao = _gl.GenVertexArray();
        _vbo = _gl.GenBuffer();
        _meshVbo = _gl.GenBuffer();
        _meshVao = _gl.GenVertexArray();
        _gizmoVbo = _gl.GenBuffer();
        _gizmoVao = _gl.GenVertexArray();

        _gl.BindVertexArray(_vao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _vbo);
        unsafe
        {
            fixed (float* data = GridVertices)
                _gl.BufferData(BufferTargetARB.ArrayBuffer,
                    (nuint)(GridVertices.Length * sizeof(float)), data, BufferUsageARB.StaticDraw);
        }

        const uint stride = 6 * sizeof(float);
        _gl.EnableVertexAttribArray(0);
        unsafe { _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, stride, (void*)0); }
        _gl.EnableVertexAttribArray(1);
        unsafe { _gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, stride, (void*)(3 * sizeof(float))); }

        _gl.BindVertexArray(_meshVao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _meshVbo);
        _gl.EnableVertexAttribArray(0);
        _gl.EnableVertexAttribArray(1);
        unsafe
        {
            const uint meshStride = 11 * sizeof(float);
            _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, meshStride, (void*)0);
            _gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, meshStride, (void*)(3 * sizeof(float)));
            _gl.EnableVertexAttribArray(2);
            _gl.VertexAttribPointer(2, 3, VertexAttribPointerType.Float, false, meshStride, (void*)(6 * sizeof(float)));
            _gl.EnableVertexAttribArray(3);
            _gl.VertexAttribPointer(3, 2, VertexAttribPointerType.Float, false, meshStride, (void*)(9 * sizeof(float)));
        }
        _gl.BindVertexArray(_gizmoVao);
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _gizmoVbo);
        _gl.EnableVertexAttribArray(0);
        _gl.EnableVertexAttribArray(1);
        unsafe
        {
            _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 6 * sizeof(float), (void*)0);
            _gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, 6 * sizeof(float), (void*)(3 * sizeof(float)));
        }
        _gl.BindVertexArray(_vao);

        _yawLocation = _gl.GetUniformLocation(_program, "uYaw");
        _pitchLocation = _gl.GetUniformLocation(_program, "uPitch");
        _distanceLocation = _gl.GetUniformLocation(_program, "uDistance");
        _targetLocation = _gl.GetUniformLocation(_program, "uTarget");
        _aspectLocation = _gl.GetUniformLocation(_program, "uAspect");
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        if (_gl is null) return;
        _gl.DeleteBuffer(_vbo);
        _gl.DeleteBuffer(_meshVbo);
        _gl.DeleteBuffer(_gizmoVbo);
        _gl.DeleteVertexArray(_meshVao);
        _gl.DeleteVertexArray(_gizmoVao);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
        _gl.Dispose();
        _gl = null;
    }

    protected override void OnOpenGlLost()
    {
        _gl = null;
        _program = _vao = _vbo = _meshVbo = _meshVao = _gizmoVbo = _gizmoVao = 0;
    }

    protected override void OnOpenGlRender(GlInterface gl, int fb)
    {
        if (_gl is null) return;
        var width = Math.Max(1, (int)Bounds.Width);
        var height = Math.Max(1, (int)Bounds.Height);

        _gl.Viewport(0, 0, (uint)width, (uint)height);
        _gl.ClearColor(0.075f, 0.09f, 0.13f, 1f);
        _gl.Clear(ClearBufferMask.ColorBufferBit | ClearBufferMask.DepthBufferBit);
        _gl.UseProgram(_program);
        _gl.Uniform1(_yawLocation, _camera.Yaw);
        _gl.Uniform1(_pitchLocation, _camera.Pitch);
        _gl.Uniform1(_distanceLocation, _camera.Distance);
        _gl.Uniform3(_targetLocation, _camera.Target.X, _camera.Target.Y, _camera.Target.Z);
        _gl.Uniform1(_aspectLocation, (float)width / height);
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Lines, 0, (uint)(GridVertices.Length / 6));

        if (_pendingMesh is not null)
        {
            UploadMesh(_pendingMesh);
            _pendingMesh = null;
        }
        if (_meshVertexCount > 0)
        {
            _gl.BindVertexArray(_meshVao);
            _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)_meshVertexCount);
            _gl.BindVertexArray(_vao);
        }

        if (_constructionPlacementPlane.HasValue || ActiveWorkPlane is { IsVisible: true })
            DrawConstructionPlaneOverlay();
        if (HasSelection)
            DrawTransformGizmo();
        if (_distanceMeasurementPoints.Count > 0)
            DrawDistanceMeasurementOverlay();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _dragging = true;
            _pointerMoved = false;
            _pointerDown = _lastPointer = e.GetPosition(this);
            _gizmoAxis = (_distanceMeasureMode || IsConstructionPlacementMode) ? -1 : TryBeginGizmoDrag(_pointerDown);
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_dragging && !_pointerMoved && _gizmoAxis < 0)
        {
            if (_constructionPlacementPlane is { } placementPlane)
            {
                if (TryCreateViewportRay(e.GetPosition(this), out var rayOrigin, out var rayDirection) &&
                    ConstructionPlaneService.TryIntersectRay(rayOrigin, rayDirection, placementPlane, out var point))
                {
                    if (GridSnappingEnabled)
                        point = ConstructionPlaneService.SnapPointToPlaneGrid(point, placementPlane, GridSnapIncrement);
                    _constructionPreviewPoint = point;
                    if (PlaceSelectionOrigin(point))
                        ConstructionPointPlaced?.Invoke(point);
                    RequestNextFrameRendering();
                }
            }
            else if (_distanceMeasureMode)
            {
                if (TryPickSurfacePoint(e.GetPosition(this), out var point))
                {
                    if (_distanceMeasurementPoints.Count == 2)
                        _distanceMeasurementPoints.Clear();
                    _distanceMeasurementPoints.Add(point);
                    DistanceMeasurementChanged?.Invoke(this, EventArgs.Empty);
                }
            }
            else
            {
                TrySelectAt(e.GetPosition(this), e.KeyModifiers.HasFlag(KeyModifiers.Control), e.KeyModifiers.HasFlag(KeyModifiers.Shift));
            }
        }
        _dragging = false;
        _gizmoAxis = -1;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging)
        {
            if (_constructionPlacementPlane is { } previewPlane)
                UpdateConstructionPreview(e.GetPosition(this), previewPlane);
            return;
        }
        var current = e.GetPosition(this);
        if (_gizmoAxis >= 0)
        {
            _pointerMoved = true;
            var delta = (float)((current.X - _gizmoStartPointer.X) * _gizmoScreenDirection.X
                              + (current.Y - _gizmoStartPointer.Y) * _gizmoScreenDirection.Y)
                        * _gizmoWorldPerPixel;
            ApplyGizmoDrag(delta, current);
            return;
        }
        if (Math.Abs(current.X - _pointerDown.X) + Math.Abs(current.Y - _pointerDown.Y) > 5)
            _pointerMoved = true;
        if (!_pointerMoved) return;
        _camera.Orbit((float)(current.X - _lastPointer.X), (float)(current.Y - _lastPointer.Y));
        _lastPointer = current;
        if (_constructionPlacementPlane is { } activePlane)
            UpdateConstructionPreview(current, activePlane);
        RequestNextFrameRendering();
    }

    private void UpdateConstructionPreview(Point pointer, CustomConstructionPlane plane)
    {
        if (!TryCreateViewportRay(pointer, out var rayOrigin, out var rayDirection) ||
            !ConstructionPlaneService.TryIntersectRay(rayOrigin, rayDirection, plane, out var point))
        {
            _constructionPreviewPoint = null;
            RequestNextFrameRendering();
            return;
        }

        _constructionPreviewPoint = GridSnappingEnabled
            ? ConstructionPlaneService.SnapPointToPlaneGrid(point, plane, GridSnapIncrement)
            : point;
        RequestNextFrameRendering();
    }

    private bool TryCreateViewportRay(Point pointer, out Vector3 rayOrigin, out Vector3 rayDirection)
    {
        rayOrigin = default;
        rayDirection = default;
        var width = (float)Bounds.Width;
        var height = (float)Bounds.Height;
        if (!float.IsFinite(width) || !float.IsFinite(height) || width <= 0f || height <= 0f)
            return false;

        var ndcX = (float)(2d * pointer.X / width - 1d);
        var ndcY = (float)(1d - 2d * pointer.Y / height);
        var aspect = width / height;
        var cosPitch = MathF.Cos(_camera.Pitch);
        var sinPitch = MathF.Sin(_camera.Pitch);
        var cosYaw = MathF.Cos(_camera.Yaw);
        var sinYaw = MathF.Sin(_camera.Yaw);

        Vector3 InverseCameraRotation(Vector3 value)
        {
            var unpitched = new Vector3(
                value.X,
                value.Y * cosPitch + value.Z * sinPitch,
                -value.Y * sinPitch + value.Z * cosPitch);
            return new Vector3(
                unpitched.X * cosYaw + unpitched.Z * sinYaw,
                unpitched.Y,
                -unpitched.X * sinYaw + unpitched.Z * cosYaw);
        }

        var cameraOffset = InverseCameraRotation(new Vector3(0f, 0f, -_camera.Distance));
        rayOrigin = _camera.Target + cameraOffset;
        rayDirection = Vector3.Normalize(InverseCameraRotation(new Vector3(ndcX * aspect, ndcY, 1f)));
        return float.IsFinite(rayDirection.X) && float.IsFinite(rayDirection.Y) && float.IsFinite(rayDirection.Z);
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        _camera.Zoom((float)e.Delta.Y);
        RequestNextFrameRendering();
        e.Handled = true;
    }

    public void ImportMeshes(IEnumerable<SceneObject> imported)
    {
        var items = imported?.ToArray() ?? throw new ArgumentNullException(nameof(imported));
        if (items.Length == 0) return;
        if (_sceneObjects.Count + items.Length > 1000)
            throw new InvalidDataException("A scene can contain at most 1,000 objects.");

        // Validate the complete prospective scene before changing history or live scene state.
        SceneProjectSerializer.ValidateObjectCollection(_sceneObjects.Concat(items).ToArray());
        SaveUndoState();
        _sceneObjects.AddRange(items);
        _selectedObjectIndex = _sceneObjects.Count - 1;
        _selectedObjectIndices.Clear();
        _selectedObjectIndices.Add(_selectedObjectIndex);
        RebuildSceneMesh();
    }

    public Task ExportObjAsync(Stream destination, CancellationToken cancellationToken = default) =>
        MeshFileService.ExportObjAsync(destination, _sceneObjects, cancellationToken);

    public Task ExportStlAsync(Stream destination, CancellationToken cancellationToken = default) =>
        MeshFileService.ExportStlAsync(destination, _sceneObjects, cancellationToken);

    public Task ExportGlbAsync(Stream destination, CancellationToken cancellationToken = default) =>
        MeshFileService.ExportGlbAsync(destination, _sceneObjects, cancellationToken);

    public Task ExportPlyAsync(Stream destination, CancellationToken cancellationToken = default) =>
        MeshFileService.ExportPlyAsync(destination, _sceneObjects, cancellationToken);

    public SliceResult CreateSlicePreview(PrintProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return SlicerEngine.Slice(_sceneObjects, profile, SceneUnit, cancellationToken);
    }

    public async Task<SliceResult> SliceToGCodeAsync(Stream destination, PrintProfile profile, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(profile);
        if (!destination.CanWrite)
            throw new ArgumentException("The destination stream must be writable.", nameof(destination));

        var result = SlicerEngine.Slice(_sceneObjects, profile, SceneUnit, cancellationToken);

        // Generate and validate completely before touching the caller's destination.
        // This prevents malformed output from leaving a partially written print file.
        await using var validatedOutput = new MemoryStream();
        await GCodeExporter.WriteAsync(validatedOutput, result, profile, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var gcode = System.Text.Encoding.UTF8.GetString(validatedOutput.GetBuffer(), 0, checked((int)validatedOutput.Length));
        var analysis = GCodeAnalyzer.Analyze(gcode);
        if (!analysis.IsValid)
        {
            var details = string.Join("; ", analysis.Issues.Take(5)
                .Select(issue => $"line {issue.LineNumber}: {issue.Message}"));
            var remaining = analysis.Issues.Count > 5 ? $" (and {analysis.Issues.Count - 5} more)" : string.Empty;
            throw new InvalidDataException($"Generated G-code failed validation: {details}{remaining}");
        }

        validatedOutput.Position = 0;
        await validatedOutput.CopyToAsync(destination, cancellationToken);
        return result;
    }

    public Task SaveProjectAsync(Stream destination, CancellationToken cancellationToken = default) =>
        SceneProjectSerializer.SaveAsync(destination, _sceneObjects, SceneUnit, _workPlanes, _activeWorkPlaneId, cancellationToken);

    public async Task LoadProjectAsync(Stream source, CancellationToken cancellationToken = default)
    {
        var project = await SceneProjectSerializer.LoadProjectAsync(source, cancellationToken);
        SaveUndoState();
        _sceneObjects.Clear();
        _sceneObjects.AddRange(project.Objects);
        SceneUnit = project.SceneUnit;
        _workPlanes.Clear();
        _workPlanes.AddRange(project.WorkPlanes);
        _activeWorkPlaneId = project.ActiveWorkPlaneId;
        _constructionPlacementPlane = null;
        _constructionPreviewPoint = null;
        _selectedObjectIndex = _sceneObjects.Count == 0 ? -1 : 0;
        _selectedObjectIndices.Clear();
        if (_selectedObjectIndex >= 0) _selectedObjectIndices.Add(_selectedObjectIndex);
        RebuildSceneMesh();
        _camera.Reset();
        FrameAll();
    }

    public void SetTransformSpace(TransformSpace space)
    {
        if (!Enum.IsDefined(space)) throw new ArgumentOutOfRangeException(nameof(space));
        _transformSpace = space;
        RequestNextFrameRendering();
    }

    private Vector3 GizmoAxisVector(int axis)
    {
        var basis = AxisVector(axis);
        if (_transformSpace == TransformSpace.World) return basis;
        if (_transformSpace == TransformSpace.WorkPlane)
        {
            if (ActiveWorkPlane is not { } workPlane) return basis;
            var frame = CoordinateFrameService.FromWorkPlane(workPlane);
            return axis switch { 0 => frame.XAxis, 1 => frame.YAxis, _ => frame.ZAxis };
        }
        if (!HasSelection) return basis;
        var world = SceneHierarchyService.GetWorldMatrix(_sceneObjects, _sceneObjects[_selectedObjectIndex].Id);
        var direction = Vector3.TransformNormal(basis, world);
        return direction.LengthSquared() > 1e-12f ? Vector3.Normalize(direction) : basis;
    }

    public void SetGizmoMode(string mode)
    {
        if (mode is not ("Move" or "Rotate" or "Scale")) return;
        _gizmoMode = mode;
        RequestNextFrameRendering();
    }

    public void ResetView()
    {
        _camera.Reset();
        RequestNextFrameRendering();
    }

    public bool FrameSelected()
    {
        if (!HasSelection) return false;
        _camera.Focus(SceneHierarchyService.GetWorldPosition(_sceneObjects, _sceneObjects[_selectedObjectIndex].Id));
        RequestNextFrameRendering();
        return true;
    }

    public bool FrameSelection()
    {
        if (_selectedObjectIndices.Count == 0) return false;

        var worldMatrices = SceneHierarchyService.GetWorldMatrices(_sceneObjects);
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        var hasVertex = false;
        foreach (var index in _selectedObjectIndices)
        {
            if (index < 0 || index >= _sceneObjects.Count) continue;
            var item = _sceneObjects[index];
            var matrix = worldMatrices[item.Id];
            foreach (var vertex in item.Mesh.Vertices)
            {
                var world = Vector3.Transform(vertex, matrix);
                if (!IsFinite(world)) continue;
                minimum = Vector3.Min(minimum, world);
                maximum = Vector3.Max(maximum, world);
                hasVertex = true;
            }
        }

        if (!hasVertex) return false;
        var center = (minimum + maximum) * 0.5f;
        var radius = 0f;
        foreach (var index in _selectedObjectIndices)
        {
            if (index < 0 || index >= _sceneObjects.Count) continue;
            var item = _sceneObjects[index];
            var matrix = worldMatrices[item.Id];
            foreach (var vertex in item.Mesh.Vertices)
            {
                var world = Vector3.Transform(vertex, matrix);
                if (IsFinite(world))
                    radius = Math.Max(radius, Vector3.Distance(center, world));
            }
        }

        var aspect = (float)(Math.Max(1, Bounds.Width) / Math.Max(1, Bounds.Height));
        _camera.Fit(center, Math.Max(radius, 0.5f), aspect);
        RequestNextFrameRendering();
        return true;
    }

    public bool FrameAll()
    {
        if (_sceneObjects.Count == 0) return false;

        var worldMatrices = SceneHierarchyService.GetWorldMatrices(_sceneObjects);
        var hasVertex = false;
        var minimum = new Vector3(float.PositiveInfinity);
        var maximum = new Vector3(float.NegativeInfinity);
        foreach (var item in _sceneObjects)
        {
            var matrix = worldMatrices[item.Id];
            foreach (var vertex in item.Mesh.Vertices)
            {
                var world = Vector3.Transform(vertex, matrix);
                if (!IsFinite(world)) continue;
                minimum = Vector3.Min(minimum, world);
                maximum = Vector3.Max(maximum, world);
                hasVertex = true;
            }
        }

        if (!hasVertex) return false;

        var center = (minimum + maximum) * 0.5f;
        var radius = 0f;
        foreach (var item in _sceneObjects)
        {
            var matrix = worldMatrices[item.Id];
            foreach (var vertex in item.Mesh.Vertices)
            {
                var world = Vector3.Transform(vertex, matrix);
                if (IsFinite(world))
                    radius = Math.Max(radius, Vector3.Distance(center, world));
            }
        }

        var aspect = (float)(Math.Max(1, Bounds.Width) / Math.Max(1, Bounds.Height));
        _camera.Fit(center, Math.Max(radius, 0.5f), aspect);
        RequestNextFrameRendering();
        return true;
    }

    public void AddCube() => AddPrimitive(PrimitiveFactory.CreateCube());

    public void AddSphere() => AddPrimitive(PrimitiveFactory.CreateUvSphere());

    public void AddCylinder() => AddPrimitive(PrimitiveFactory.CreateCylinder());

    public void AddPlane() => AddPrimitive(PrimitiveFactory.CreatePlane());

    private void AddPrimitive(MeshData mesh)
    {
        SaveUndoState();
        var objectNumber = _sceneObjects.Count + 1;
        var item = new SceneObject($"{mesh.Name} {objectNumber}", mesh)
        {
            Transform = new SceneTransform
            {
                Position = new Vector3((objectNumber - 1) * 1.35f, mesh.Name == "Plane" ? 0.015f : 0.5f, 0)
            }
        };
        _sceneObjects.Add(item);
        _selectedObjectIndex = _sceneObjects.Count - 1;
        _selectedObjectIndices.Clear();
        _selectedObjectIndices.Add(_selectedObjectIndex);
        RebuildSceneMesh();
    }

    public void SelectObject(int index)
    {
        if (index < 0 || index >= _sceneObjects.Count) return;
        _selectedObjectIndex = index;
        _selectedObjectIndices.Clear();
        _selectedObjectIndices.Add(index);
        RebuildSceneMesh();
    }

    public bool SelectGroupMembers(string groupName)
    {
        if (string.IsNullOrWhiteSpace(groupName)) return false;
        var members = _sceneObjects.Select((item, index) => (item, index))
            .Where(pair => string.Equals(pair.item.GroupName, groupName, StringComparison.Ordinal))
            .Select(pair => pair.index).ToArray();
        if (members.Length == 0) return false;
        _selectedObjectIndices.Clear();
        foreach (var index in members) _selectedObjectIndices.Add(index);
        _selectedObjectIndex = members[0];
        RebuildSceneMesh();
        return true;
    }

    public bool GroupSelection(string name)
    {
        var normalized = name?.Trim();
        if (_selectedObjectIndices.Count < 2)
            throw new InvalidOperationException("Select at least two objects before creating a group.");
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > 80)
            throw new ArgumentException("Group names must contain 1–80 characters.", nameof(name));
        var selected = _selectedObjectIndices.ToHashSet();
        var conflictingGroup = _sceneObjects
            .Select((item, index) => (item, index))
            .Any(pair => string.Equals(pair.item.GroupName, normalized, StringComparison.OrdinalIgnoreCase) &&
                         !selected.Contains(pair.index));
        if (conflictingGroup)
            throw new InvalidOperationException($"A group named '{normalized}' already exists. Choose a different name to avoid merging groups accidentally.");
        SaveUndoState();
        foreach (var index in _selectedObjectIndices)
            _sceneObjects[index].GroupName = normalized;
        RebuildSceneMesh();
        return true;
    }

    public bool RenameSelectedGroup(string name)
    {
        if (!HasSelection || string.IsNullOrWhiteSpace(_sceneObjects[_selectedObjectIndex].GroupName))
            return false;
        var normalized = name?.Trim();
        if (string.IsNullOrWhiteSpace(normalized) || normalized.Length > 80)
            throw new ArgumentException("Group names must contain 1–80 characters.", nameof(name));
        var oldName = _sceneObjects[_selectedObjectIndex].GroupName;
        if (string.Equals(oldName, normalized, StringComparison.Ordinal)) return false;
        if (_sceneObjects.Any(item => !string.Equals(item.GroupName, oldName, StringComparison.Ordinal) &&
            string.Equals(item.GroupName, normalized, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException($"A different group named '{normalized}' already exists. Choose a unique name.");
        SaveUndoState();
        foreach (var item in _sceneObjects.Where(item => string.Equals(item.GroupName, oldName, StringComparison.Ordinal)))
            item.GroupName = normalized;
        if (_collapsedGroups.Remove(oldName!))
            _collapsedGroups.Add(normalized);
        RebuildSceneMesh();
        return true;
    }

    public bool SetSelectedGroupHidden(bool hidden)
    {
        var groupName = SelectedGroupName;
        if (string.IsNullOrWhiteSpace(groupName)) return false;
        SaveUndoState();
        foreach (var item in _sceneObjects.Where(item => item.GroupName == groupName))
            item.IsHidden = hidden;
        if (hidden)
        {
            foreach (var index in _selectedObjectIndices.Where(index => _sceneObjects[index].GroupName == groupName).ToArray())
                _selectedObjectIndices.Remove(index);
            if (HasSelection && !_selectedObjectIndices.Contains(_selectedObjectIndex))
                _selectedObjectIndex = _selectedObjectIndices.Count == 0 ? -1 : _selectedObjectIndices.Max();
        }
        RebuildSceneMesh();
        return true;
    }

    public bool ApplySelectedGroupTransform(SceneTransform desired)
    {
        ArgumentNullException.ThrowIfNull(desired);
        var groupName = SelectedGroupName;
        if (string.IsNullOrWhiteSpace(groupName)) return false;
        var memberIndices = _sceneObjects.Select((item, index) => (item, index))
            .Where(pair => string.Equals(pair.item.GroupName, groupName, StringComparison.Ordinal))
            .Select(pair => pair.index).ToArray();
        var lockedIds = SceneHierarchyService.GetEffectivelyLockedIds(_sceneObjects);
        if (memberIndices.Length == 0 || memberIndices.Any(index => lockedIds.Contains(_sceneObjects[index].Id))) return false;
        var targets = FilterTopLevelTransformTargets(memberIndices);
        var anchor = SceneHierarchyService.GetWorldTransform(_sceneObjects, _sceneObjects[_selectedObjectIndex].Id);
        if (!IsFinite(desired.Position) || !IsFinite(desired.RotationDegrees) || !IsFinite(desired.Scale) ||
            desired.Scale.X <= 0 || desired.Scale.Y <= 0 || desired.Scale.Z <= 0 ||
            desired.Scale.X > 20 || desired.Scale.Y > 20 || desired.Scale.Z > 20)
            throw new ArgumentOutOfRangeException(nameof(desired), "Transform values must be finite and scale must be greater than 0 and no more than 20.");

        var ratio = desired.Scale / anchor.Scale;
        var starts = targets.ToDictionary(index => index,
            index => SceneHierarchyService.GetWorldTransform(_sceneObjects, _sceneObjects[index].Id));
        if (starts.Values.Any(item =>
        {
            var next = item.Scale * ratio;
            return next.X < 0.05f || next.Y < 0.05f || next.Z < 0.05f ||
                   next.X > 20f || next.Y > 20f || next.Z > 20f;
        }))
            throw new ArgumentOutOfRangeException(nameof(desired), "The group scale would move one or more objects outside the supported 0.05–20 range.");

        var radians = (desired.RotationDegrees - anchor.RotationDegrees) * (MathF.PI / 180f);
        var deltaRotation = Quaternion.CreateFromYawPitchRoll(radians.Y, radians.X, radians.Z);
        SaveUndoState();
        foreach (var (index, item) in starts)
        {
            var relative = item.Position - anchor.Position;
            var nextWorld = new SceneTransform
            {
                Position = desired.Position + Vector3.Transform(relative * ratio, deltaRotation),
                RotationDegrees = item.RotationDegrees + (desired.RotationDegrees - anchor.RotationDegrees),
                Scale = item.Scale * ratio
            };
            if (index == _selectedObjectIndex) nextWorld = desired;
            SceneHierarchyService.SetWorldTransform(_sceneObjects, _sceneObjects[index].Id, nextWorld);
        }
        RebuildSceneMesh();
        return true;
    }

    public bool SetSelectedGroupLocked(bool locked)
    {
        var groupName = SelectedGroupName;
        if (string.IsNullOrWhiteSpace(groupName)) return false;
        SaveUndoState();
        foreach (var item in _sceneObjects.Where(item => item.GroupName == groupName))
            item.IsLocked = locked;
        RebuildSceneMesh();
        return true;
    }

    public bool UngroupSelection()
    {
        var groupName = SelectedGroupName;
        if (string.IsNullOrWhiteSpace(groupName)) return false;
        SaveUndoState();
        foreach (var item in _sceneObjects.Where(item => string.Equals(item.GroupName, groupName, StringComparison.Ordinal)))
            item.GroupName = null;
        RebuildSceneMesh();
        return true;
    }

    public bool RenameSelected(string name)
    {
        if (!HasSelection) return false;
        var normalized = name?.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
            throw new ArgumentException("Object name cannot be empty.", nameof(name));
        if (normalized.Length > 80)
            throw new ArgumentException("Object names must be 80 characters or fewer.", nameof(name));
        if (_sceneObjects.Where((_, index) => index != _selectedObjectIndex)
            .Any(item => string.Equals(item.Name, normalized, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Another object already uses that name.", nameof(name));

        if (string.Equals(_sceneObjects[_selectedObjectIndex].Name, normalized, StringComparison.Ordinal))
            return false;

        SaveUndoState();
        _sceneObjects[_selectedObjectIndex].Name = normalized;
        RebuildSceneMesh();
        return true;
    }

    public void SetSelectedDimensions(Vector3 dimensions)
    {
        if (!HasSelection) throw new InvalidOperationException("Select one object before setting dimensions.");
        var item = _sceneObjects[_selectedObjectIndex];
        if (SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, item.Id))
            throw new InvalidOperationException("The selected object or its parent is locked.");
        var transform = PrecisionEngineeringService.SetLocalDimensions(item, dimensions);
        if (!IsFinite(transform.Scale) || transform.Scale.X > 20 || transform.Scale.Y > 20 || transform.Scale.Z > 20)
            throw new ArgumentOutOfRangeException(nameof(dimensions), "Requested dimensions exceed the supported object scale range.");
        SaveUndoState();
        item.Transform = transform;
        RebuildSceneMesh();
    }

    /// <summary>Aligns the active selected object to the other selected object's world bounds.</summary>
    public void AlignSelectedBounds(EngineeringAxis axis, BoundsAnchor movingAnchor, BoundsAnchor referenceAnchor)
    {
        if (_selectedObjectIndices.Count != 2 || !HasSelection)
            throw new InvalidOperationException("Select exactly two objects. The active object is moved; the other is the reference.");
        var moving = _sceneObjects[_selectedObjectIndex];
        var referenceIndex = _selectedObjectIndices.Single(index => index != _selectedObjectIndex);
        var reference = _sceneObjects[referenceIndex];
        if (SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, moving.Id) ||
            SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, reference.Id))
            throw new InvalidOperationException("Both selected objects and their parents must be unlocked.");
        var transform = PrecisionEngineeringService.Align(moving, reference, axis, movingAnchor, referenceAnchor);
        SaveUndoState();
        moving.Transform = transform;
        RebuildSceneMesh();
    }

    public void SnapSelectedPosition(float increment)
    {
        if (!HasSelection) throw new InvalidOperationException("Select an object before snapping its position.");
        var item = _sceneObjects[_selectedObjectIndex];
        if (SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, item.Id))
            throw new InvalidOperationException("The selected object or its parent is locked.");
        var transform = PrecisionEngineeringService.SnapPosition(item, increment);
        SaveUndoState();
        item.Transform = transform;
        RebuildSceneMesh();
    }

    public void SetSelectedTransform(SceneTransform transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        if (!HasSelection || SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[_selectedObjectIndex].Id)) return;
        if (!IsFinite(transform.Position) || !IsFinite(transform.RotationDegrees) || !IsFinite(transform.Scale) ||
            transform.Scale.X <= 0 || transform.Scale.Y <= 0 || transform.Scale.Z <= 0 ||
            transform.Scale.X > 20 || transform.Scale.Y > 20 || transform.Scale.Z > 20)
            throw new ArgumentOutOfRangeException(nameof(transform), "Transform values must be finite and scale must be greater than 0 and no more than 20.");
        SaveUndoState();
        _sceneObjects[_selectedObjectIndex].Transform = transform;
        RebuildSceneMesh();
    }

    public void SetSelectedWorldTransform(SceneTransform transform)
    {
        ArgumentNullException.ThrowIfNull(transform);
        if (!HasSelection || SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[_selectedObjectIndex].Id)) return;
        if (!IsFinite(transform.Position) || !IsFinite(transform.RotationDegrees) || !IsFinite(transform.Scale) ||
            transform.Scale.X <= 0 || transform.Scale.Y <= 0 || transform.Scale.Z <= 0 ||
            transform.Scale.X > 20 || transform.Scale.Y > 20 || transform.Scale.Z > 20)
            throw new ArgumentOutOfRangeException(nameof(transform), "Transform values must be finite and scale must be greater than 0 and no more than 20.");
        var preview = _sceneObjects.Select(item => new SceneObject(item.Name, item.Mesh, item.Id)
        {
            ParentId = item.ParentId, Transform = item.Transform, Material = item.Material
        }).ToList();
        SceneHierarchyService.SetWorldTransform(preview, _sceneObjects[_selectedObjectIndex].Id, transform);
        SaveUndoState();
        SceneHierarchyService.SetWorldTransform(_sceneObjects, _sceneObjects[_selectedObjectIndex].Id, transform);
        RebuildSceneMesh();
    }

    public bool SetSelectionTransform(SceneTransform desired)
    {
        ArgumentNullException.ThrowIfNull(desired);
        if (!HasSelection) return false;

        var targets = GetTopLevelTransformTargets();
        var lockedIds = SceneHierarchyService.GetEffectivelyLockedIds(_sceneObjects);
        if (targets.Length == 0 || targets.Any(index => lockedIds.Contains(_sceneObjects[index].Id)))
            return false;
        if (!IsFinite(desired.Position) || !IsFinite(desired.RotationDegrees) || !IsFinite(desired.Scale) ||
            desired.Scale.X <= 0 || desired.Scale.Y <= 0 || desired.Scale.Z <= 0 ||
            desired.Scale.X > 20 || desired.Scale.Y > 20 || desired.Scale.Z > 20)
            throw new ArgumentOutOfRangeException(nameof(desired), "Transform values must be finite and scale must be greater than 0 and no more than 20.");

        var anchor = SceneHierarchyService.GetWorldTransform(_sceneObjects, _sceneObjects[_selectedObjectIndex].Id);
        var ratio = desired.Scale / anchor.Scale;
        var starts = targets.ToDictionary(index => index,
            index => SceneHierarchyService.GetWorldTransform(_sceneObjects, _sceneObjects[index].Id));
        if (starts.Values.Any(start =>
        {
            var nextScale = start.Scale * ratio;
            return nextScale.X < 0.05f || nextScale.Y < 0.05f || nextScale.Z < 0.05f ||
                   nextScale.X > 20f || nextScale.Y > 20f || nextScale.Z > 20f;
        }))
            throw new ArgumentOutOfRangeException(nameof(desired), "The selection scale would move one or more objects outside the supported 0.05–20 range.");

        var radians = (desired.RotationDegrees - anchor.RotationDegrees) * (MathF.PI / 180f);
        var deltaRotation = Quaternion.CreateFromYawPitchRoll(radians.Y, radians.X, radians.Z);
        SaveUndoState();
        foreach (var (index, start) in starts)
        {
            var relative = start.Position - anchor.Position;
            var nextWorld = new SceneTransform
            {
                Position = desired.Position + Vector3.Transform(relative * ratio, deltaRotation),
                RotationDegrees = start.RotationDegrees + (desired.RotationDegrees - anchor.RotationDegrees),
                Scale = start.Scale * ratio
            };
            if (index == _selectedObjectIndex) nextWorld = desired;
            SceneHierarchyService.SetWorldTransform(_sceneObjects, _sceneObjects[index].Id, nextWorld);
        }

        RebuildSceneMesh();
        return true;
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    public void MoveSelected(Vector3 delta)
    {
        if (!HasSelection || SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[_selectedObjectIndex].Id)) return;
        SaveUndoState();
        var item = _sceneObjects[_selectedObjectIndex];
        var localDelta = WorldDirectionToParentLocal(item, delta);
        item.Transform = item.Transform with { Position = item.Transform.Position + localDelta };
        RebuildSceneMesh();
    }

    public void RotateSelected(Vector3 deltaDegrees)
    {
        if (!HasSelection || SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[_selectedObjectIndex].Id)) return;
        SaveUndoState();
        var item = _sceneObjects[_selectedObjectIndex];
        item.Transform = item.Transform with { RotationDegrees = item.Transform.RotationDegrees + deltaDegrees };
        RebuildSceneMesh();
    }

    public void ScaleSelected(float factor)
    {
        if (!HasSelection || SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[_selectedObjectIndex].Id) || factor <= 0) return;
        SaveUndoState();
        var item = _sceneObjects[_selectedObjectIndex];
        var next = Vector3.Clamp(item.Transform.Scale * factor, new Vector3(0.05f), new Vector3(20f));
        item.Transform = item.Transform with { Scale = next };
        RebuildSceneMesh();
    }

    public string DeleteSelected()
    {
        if (!HasSelection) return "Select one or more objects to delete.";
        var targets = GetGizmoTargetIndices();
        if (targets.Length == 0) return "There are no valid objects selected.";
        var targetIds = targets.Select(index => _sceneObjects[index].Id).ToHashSet();
        foreach (var targetId in targetIds.ToArray())
            targetIds.UnionWith(SceneHierarchyService.GetDescendantIds(_sceneObjects, targetId));
        var deleteIndices = _sceneObjects.Select((item, index) => (item, index))
            .Where(pair => targetIds.Contains(pair.item.Id)).Select(pair => pair.index).ToArray();
        var lockedIds = SceneHierarchyService.GetEffectivelyLockedIds(_sceneObjects);
        if (deleteIndices.Any(index => lockedIds.Contains(_sceneObjects[index].Id)))
            return "Deletion blocked: unlock every selected object and its parent hierarchy first.";

        SaveUndoState();
        foreach (var index in deleteIndices.OrderByDescending(index => index))
            _sceneObjects.RemoveAt(index);
        _selectedObjectIndex = _sceneObjects.Count == 0 ? -1 : Math.Min(deleteIndices.Min(), _sceneObjects.Count - 1);
        _selectedObjectIndices.Clear();
        if (_selectedObjectIndex >= 0) _selectedObjectIndices.Add(_selectedObjectIndex);
        RebuildSceneMesh();
        return $"Deleted {deleteIndices.Length} object(s), including all descendants.";
    }

    public string DuplicateSelected()
    {
        if (!HasSelection) return "Select one or more objects to duplicate.";

        var targets = GetGizmoTargetIndices();
        if (targets.Length == 0) return "There are no valid objects selected.";
        var lockedIds = SceneHierarchyService.GetEffectivelyLockedIds(_sceneObjects);
        if (targets.Any(index => lockedIds.Contains(_sceneObjects[index].Id)))
            return "Duplication blocked: unlock every selected object and its parent hierarchy first.";
        if (_sceneObjects.Count + targets.Length > 1000)
            return "Duplication blocked: a scene can contain at most 1,000 objects.";

        var groupCopies = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var groupName in targets.Select(index => _sceneObjects[index].GroupName)
                     .Where(name => !string.IsNullOrWhiteSpace(name))
                     .Distinct(StringComparer.Ordinal))
        {
            groupCopies[groupName!] = CreateUniqueGroupCopyName(groupName!);
        }

        SaveUndoState();
        var sourceItems = targets.Select(index => _sceneObjects[index]).ToArray();
        var copiedSourceIds = sourceItems.Select(source => source.Id).ToHashSet();
        var duplicateBySource = sourceItems.ToDictionary(source => source.Id, source =>
            new SceneObject(CreateUniqueCopyName(source.Name), source.Mesh)
            {
                GroupName = source.GroupName is { } groupName ? groupCopies[groupName] : null,
                IsHidden = source.IsHidden,
                IsLocked = false,
                Material = source.Material,
                Transform = source.ParentId is { } parentId && copiedSourceIds.Contains(parentId)
                    ? source.Transform
                    : source.Transform with { Position = source.Transform.Position + new Vector3(0.5f, 0, 0) }
            });
        foreach (var source in sourceItems)
        {
            var duplicate = duplicateBySource[source.Id];
            duplicate.ParentId = source.ParentId is { } parentId && duplicateBySource.TryGetValue(parentId, out var copiedParent)
                ? copiedParent.Id
                : source.ParentId;
        }
        var duplicates = sourceItems.Select(source => duplicateBySource[source.Id]).ToList();

        var firstDuplicateIndex = _sceneObjects.Count;
        _sceneObjects.AddRange(duplicates);
        _selectedObjectIndices.Clear();
        for (var index = firstDuplicateIndex; index < _sceneObjects.Count; index++)
            _selectedObjectIndices.Add(index);
        _selectedObjectIndex = firstDuplicateIndex;
        RebuildSceneMesh();
        return $"Duplicated {targets.Length} object(s), preserving group membership.";
    }

    public bool DuplicateSelectedGroup(string groupName)
    {
        if (string.IsNullOrWhiteSpace(groupName)) return false;
        var members = _sceneObjects.Select((item, index) => (item, index))
            .Where(pair => string.Equals(pair.item.GroupName, groupName, StringComparison.Ordinal))
            .ToArray();
        if (members.Length == 0) return false;
        if (members.Any(pair => SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, pair.item.Id)))
            throw new InvalidOperationException("Unlock every object in the group before duplicating it.");
        if (_sceneObjects.Count + members.Length > 1000)
            throw new InvalidOperationException("Duplicating this group would exceed the 1,000-object scene limit.");

        var duplicateGroupName = CreateUniqueGroupCopyName(groupName);
        var sourceItems = members.Select(pair => pair.item).ToArray();
        var copiedSourceIds = sourceItems.Select(source => source.Id).ToHashSet();
        SaveUndoState();
        var duplicateBySource = sourceItems.ToDictionary(source => source.Id, source =>
            new SceneObject(CreateUniqueCopyName(source.Name), source.Mesh)
            {
                GroupName = duplicateGroupName,
                IsHidden = source.IsHidden,
                IsLocked = false,
                Material = source.Material,
                Transform = source.ParentId is { } parentId && copiedSourceIds.Contains(parentId)
                    ? source.Transform
                    : source.Transform with { Position = source.Transform.Position + new Vector3(0.5f, 0, 0) }
            });
        foreach (var source in sourceItems)
        {
            var duplicate = duplicateBySource[source.Id];
            duplicate.ParentId = source.ParentId is { } parentId && duplicateBySource.TryGetValue(parentId, out var copiedParent)
                ? copiedParent.Id
                : source.ParentId;
        }
        var duplicates = sourceItems.Select(source => duplicateBySource[source.Id]).ToList();

        var firstDuplicateIndex = _sceneObjects.Count;
        _sceneObjects.AddRange(duplicates);
        _selectedObjectIndices.Clear();
        for (var index = firstDuplicateIndex; index < _sceneObjects.Count; index++)
            _selectedObjectIndices.Add(index);
        _selectedObjectIndex = firstDuplicateIndex;
        RebuildSceneMesh();
        return true;
    }

    private string CreateUniqueGroupCopyName(string sourceName)
    {
        var copyNumber = 1;
        while (true)
        {
            var suffix = copyNumber == 1 ? " Copy" : $" Copy {copyNumber}";
            var candidate = sourceName + suffix;
            if (candidate.Length > 80)
                candidate = sourceName[..Math.Max(1, 80 - suffix.Length)] + suffix;
            if (!_sceneObjects.Any(item => string.Equals(item.GroupName, candidate, StringComparison.OrdinalIgnoreCase)))
                return candidate;
            copyNumber++;
        }
    }

    private string CreateUniqueCopyName(string sourceName)
    {
        const int maxNameLength = 80;
        var copyNumber = 1;
        while (true)
        {
            var suffix = copyNumber == 1 ? " Copy" : $" Copy {copyNumber}";
            var baseLength = Math.Max(1, maxNameLength - suffix.Length);
            var candidate = sourceName[..Math.Min(sourceName.Length, baseLength)] + suffix;
            if (!_sceneObjects.Any(item => string.Equals(item.Name, candidate, StringComparison.OrdinalIgnoreCase)))
                return candidate;
            copyNumber++;
        }
    }

    public string InspectSelectedTopology()
    {
        if (!HasSelection) return "Select one or more objects to inspect topology.";
        var targets = GetGizmoTargetIndices();
        if (targets.Length == 0) return "There are no valid objects selected.";

        var reports = targets.Select(index =>
        {
            var item = _sceneObjects[index];
            return (item.Name, Report: MeshValidationService.Analyze(item.Mesh));
        }).ToArray();

        var invalid = reports.Where(item => !item.Report.IsClosedSolidCandidate).ToArray();
        if (invalid.Length == 0)
            return $"Mesh validation passed for {reports.Length} mesh(es): finite, non-degenerate triangles; no duplicate faces; closed manifold topology; consistent local winding. Self-intersections, shell nesting, and global outward orientation are not checked.";

        var details = invalid.Take(3).Select(item =>
        {
            var report = item.Report;
            return $"{item.Name}: {report.ErrorCount} error(s), {report.WarningCount} warning(s), " +
                $"{report.Quality.DegenerateTriangleCount} degenerate triangle(s), " +
                $"{report.Quality.NonFiniteVertexCount} non-finite vertex/vertices, " +
                $"{report.DuplicateTriangleCount} duplicate face(s), " +
                $"{report.Topology.BoundaryEdgeCount} boundary edge(s), " +
                $"{report.Topology.NonManifoldEdgeCount} non-manifold edge(s), " +
                $"{report.Topology.InconsistentOrientationEdgeCount} winding issue(s)";
        });
        var remaining = invalid.Length > 3 ? $" · and {invalid.Length - 3} more" : "";
        return $"Mesh validation findings · {string.Join("; ", details)}{remaining}. Self-intersections, shell nesting, and global outward orientation are not checked.";
    }

    public string ExtrudeSelectedFaces(IEnumerable<int> faceIndices, float distance)
    {
        if (!HasSelection || _selectedObjectIndices.Count != 1) return "Select exactly one mesh object.";
        var index = _selectedObjectIndex;
        if (SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[index].Id))
            return "Extrusion blocked: unlock the selected object and its parents first.";
        var edited = MeshEditingService.ExtrudeFaces(_sceneObjects[index].Mesh, faceIndices, distance);
        SaveUndoState();
        _sceneObjects[index].Mesh = edited;
        RebuildSceneMesh();
        SceneChanged?.Invoke(this, EventArgs.Empty);
        return $"Extruded selected face(s) on {_sceneObjects[index].Name}. Undo is available.";
    }

    public string InsetSelectedFaces(IEnumerable<int> faceIndices, float amount)
    {
        if (!HasSelection || _selectedObjectIndices.Count != 1) return "Select exactly one mesh object.";
        var index = _selectedObjectIndex;
        if (SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[index].Id))
            return "Inset blocked: unlock the selected object and its parents first.";
        var edited = MeshEditingService.InsetFaces(_sceneObjects[index].Mesh, faceIndices, amount);
        SaveUndoState();
        _sceneObjects[index].Mesh = edited;
        RebuildSceneMesh();
        SceneChanged?.Invoke(this, EventArgs.Empty);
        return $"Inset selected face(s) on {_sceneObjects[index].Name}. Undo is available.";
    }

    public string BevelSelectedEdges(IEnumerable<int> edgeIndices, float width)
    {
        if (!HasSelection || _selectedObjectIndices.Count != 1) return "Select exactly one mesh object.";
        var index = _selectedObjectIndex;
        if (SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[index].Id))
            return "Bevel blocked: unlock the selected object and its parents first.";
        var edited = MeshBevelService.BevelEdges(_sceneObjects[index].Mesh, edgeIndices, width);
        SaveUndoState();
        _sceneObjects[index].Mesh = edited;
        RebuildSceneMesh();
        SceneChanged?.Invoke(this, EventArgs.Empty);
        return $"Beveled selected edge(s) on {_sceneObjects[index].Name}. Undo is available.";
    }

    public string SetSelectedMaterial(Vector3 baseColor, float metallic, float roughness)
    {
        if (!HasSelection || _selectedObjectIndices.Count != 1) return "Select exactly one object to edit its material.";
        var index = _selectedObjectIndex;
        if (SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[index].Id))
            return "Material editing blocked: unlock the selected object and its parents first.";
        var material = new SceneMaterial(baseColor, metallic, roughness);
        if (material == _sceneObjects[index].Material) return "Material is unchanged.";
        SaveUndoState();
        _sceneObjects[index].Material = material;
        RebuildSceneMesh();
        return $"Material updated for {_sceneObjects[index].Name}. Undo is available.";
    }

    public string SmoothSelectedMesh(int iterations, float strength, bool preserveBoundary = true)
    {
        if (!HasSelection || _selectedObjectIndices.Count != 1) return "Select exactly one mesh object.";
        var index = _selectedObjectIndex;
        if (SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[index].Id))
            return "Mesh smoothing blocked: unlock the selected object and its parents first.";
        var edited = MeshSmoothingService.Smooth(_sceneObjects[index].Mesh, iterations, strength, preserveBoundary);
        SaveUndoState();
        _sceneObjects[index].Mesh = edited;
        RebuildSceneMesh();
        SceneChanged?.Invoke(this, EventArgs.Empty);
        return $"Smoothed {_sceneObjects[index].Name} ({iterations} iteration(s), strength {strength:0.##}). Undo is available.";
    }

    public string MoveSelectedVertices(IEnumerable<int> vertexIndices, Vector3 offset)
    {
        if (!HasSelection || _selectedObjectIndices.Count != 1) return "Select exactly one mesh object.";
        var index = _selectedObjectIndex;
        if (SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[index].Id))
            return "Vertex movement blocked: unlock the selected object and its parents first.";
        var edited = MeshVertexEditingService.MoveVertices(_sceneObjects[index].Mesh, vertexIndices, offset);
        SaveUndoState();
        _sceneObjects[index].Mesh = edited;
        RebuildSceneMesh();
        SceneChanged?.Invoke(this, EventArgs.Empty);
        return $"Moved selected vertex position(s) on {_sceneObjects[index].Name}. Undo is available.";
    }

    public string ScaleSelectedVertices(IEnumerable<int> vertexIndices, float factor)
    {
        if (!HasSelection || _selectedObjectIndices.Count != 1) return "Select exactly one mesh object.";
        var index = _selectedObjectIndex;
        if (SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[index].Id))
            return "Vertex scaling blocked: unlock the selected object and its parents first.";
        var edited = MeshVertexEditingService.ScaleVertices(_sceneObjects[index].Mesh, vertexIndices, factor);
        SaveUndoState();
        _sceneObjects[index].Mesh = edited;
        RebuildSceneMesh();
        SceneChanged?.Invoke(this, EventArgs.Empty);
        return $"Scaled selected vertex position(s) on {_sceneObjects[index].Name}. Undo is available.";
    }

    public string ApplyBooleanToSelection(string operation)
    {
        if (operation is not ("Union" or "Subtract" or "Intersect"))
            throw new ArgumentOutOfRangeException(nameof(operation));
        var indices = _selectedObjectIndices.OrderBy(index => index).ToArray();
        if (indices.Length != 2 || indices.Any(index => index < 0 || index >= _sceneObjects.Count))
            return "Select exactly two mesh objects for a Boolean operation.";

        var left = _sceneObjects[indices[0]];
        var right = _sceneObjects[indices[1]];
        if (SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, left.Id) ||
            SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, right.Id))
            return "Boolean operation blocked: unlock both objects and their parents first.";
        if (left.IsHidden || right.IsHidden)
            return "Show both objects before applying a Boolean operation.";
        if (_sceneObjects.Any(item => item.ParentId == left.Id || item.ParentId == right.Id))
            return "Boolean operations currently require objects without child objects.";

        var leftWorld = SceneHierarchyService.GetWorldMatrix(_sceneObjects, left.Id);
        var rightWorld = SceneHierarchyService.GetWorldMatrix(_sceneObjects, right.Id);
        var leftMesh = new MeshData(left.Mesh.Name, left.Mesh.Vertices.Select(vertex => Vector3.Transform(vertex, leftWorld)));
        var rightMesh = new MeshData(right.Mesh.Name, right.Mesh.Vertices.Select(vertex => Vector3.Transform(vertex, rightWorld)));
        var result = operation switch
        {
            "Union" => MeshBooleanService.Union(leftMesh, rightMesh),
            "Subtract" => MeshBooleanService.Subtract(leftMesh, rightMesh),
            _ => MeshBooleanService.Intersect(leftMesh, rightMesh)
        };

        SaveUndoState();
        left.Name = $"{left.Name} {operation}";
        left.Mesh = result;
        left.ParentId = null;
        left.GroupName = null;
        left.Transform = new SceneTransform();
        _sceneObjects.RemoveAt(indices[1]);
        _selectedObjectIndex = indices[0];
        _selectedObjectIndices.Clear();
        _selectedObjectIndices.Add(indices[0]);
        RebuildSceneMesh();
        SceneChanged?.Invoke(this, EventArgs.Empty);
        return $"{operation} completed on the two selected objects. Undo is available.";
    }

    public string RepairSelectedMeshes()
    {
        if (!HasSelection) return "Select one or more objects to repair.";
        var targets = GetGizmoTargetIndices();
        if (targets.Length == 0) return "There are no valid objects selected.";
        if (targets.Any(index => SceneHierarchyService.IsEffectivelyLocked(_sceneObjects, _sceneObjects[index].Id)))
            return "Repair blocked: unlock every selected object and every member of its group first.";

        var repairs = targets.Select(index => (Index: index, Result: MeshRepairService.RemoveInvalidTriangles(_sceneObjects[index].Mesh)))
            .Where(item => item.Result.RemovedTriangleCount > 0)
            .ToArray();
        if (repairs.Length == 0) return "Selected meshes contain no invalid triangles; nothing to repair.";

        SaveUndoState();
        var removedObjects = 0;
        foreach (var repair in repairs)
        {
            if (repair.Result.Mesh is null)
            {
                removedObjects++;
                continue;
            }
            _sceneObjects[repair.Index].Mesh = repair.Result.Mesh;
        }

        foreach (var repair in repairs.Where(item => item.Result.Mesh is null).OrderByDescending(item => item.Index))
            _sceneObjects.RemoveAt(repair.Index);

        var firstSurvivingIndex = repairs.Where(item => item.Result.Mesh is not null)
            .Select(item => item.Index - repairs.Count(previous => previous.Result.Mesh is null && previous.Index < item.Index))
            .DefaultIfEmpty(_sceneObjects.Count == 0 ? -1 : Math.Min(repairs.Min(item => item.Index), _sceneObjects.Count - 1))
            .Min();
        _selectedObjectIndex = firstSurvivingIndex;
        _selectedObjectIndices.Clear();
        if (_selectedObjectIndex >= 0) _selectedObjectIndices.Add(_selectedObjectIndex);
        RebuildSceneMesh();

        var removedTriangles = repairs.Sum(item => item.Result.RemovedTriangleCount);
        return $"Mesh repair complete: removed {removedTriangles} invalid triangle(s) from {repairs.Length} mesh(es); removed {removedObjects} empty object(s). Undo is available.";
    }

    public void Undo()
    {
        if (_undo.Count == 0) return;
        _redo.Push(CaptureState());
        RestoreState(_undo.Pop());
    }

    public void Redo()
    {
        if (_redo.Count == 0) return;
        _undo.Push(CaptureState());
        RestoreState(_redo.Pop());
    }

    private void SaveUndoState()
    {
        _undo.Push(CaptureState());
        _redo.Clear();
    }

    private EditorState CaptureState() =>
        new(_sceneObjects.Select(item => new ObjectState(item.Id, item.ParentId, item.Name, item.GroupName, item.IsHidden, item.IsLocked, item.Mesh, item.Material, item.Transform)).ToArray(),
            _selectedObjectIndex, _selectedObjectIndices.ToArray(), _collapsedGroups.ToArray(), _collapsedHierarchyObjects.ToArray(), SceneUnit, _workPlanes.ToArray(), _activeWorkPlaneId);

    private void RestoreState(EditorState state)
    {
        _sceneObjects.Clear();
        foreach (var item in state.Objects)
            _sceneObjects.Add(new SceneObject(item.Name, item.Mesh, item.Id) { ParentId = item.ParentId, GroupName = item.GroupName, IsHidden = item.IsHidden, IsLocked = item.IsLocked, Material = item.Material, Transform = item.Transform });
        SceneUnit = state.SceneUnit;
        _workPlanes.Clear();
        _workPlanes.AddRange(state.WorkPlanes);
        _activeWorkPlaneId = state.ActiveWorkPlaneId;
        _selectedObjectIndex = state.SelectedIndex;
        _selectedObjectIndices.Clear();
        foreach (var index in state.SelectedIndices)
            if (index >= 0 && index < _sceneObjects.Count) _selectedObjectIndices.Add(index);
        if (HasSelection) _selectedObjectIndices.Add(_selectedObjectIndex);
        _collapsedGroups.Clear();
        var restoredGroups = _sceneObjects
            .Where(item => !string.IsNullOrWhiteSpace(item.GroupName))
            .Select(item => item.GroupName!)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var groupName in state.CollapsedGroups)
            if (restoredGroups.Contains(groupName)) _collapsedGroups.Add(groupName);
        _collapsedHierarchyObjects.Clear();
        var restoredIds = _sceneObjects.Select(item => item.Id).ToHashSet();
        foreach (var objectId in state.CollapsedHierarchyObjects)
            if (restoredIds.Contains(objectId)) _collapsedHierarchyObjects.Add(objectId);
        RebuildSceneMesh();
    }

    private bool HasSelection => _selectedObjectIndex >= 0 && _selectedObjectIndex < _sceneObjects.Count;


    private bool TryPickSurfacePoint(Point pointer, out Vector3 pickedPoint)
    {
        pickedPoint = default;
        if (_sceneObjects.Count == 0) return false;

        var width = Math.Max(1d, Bounds.Width);
        var height = Math.Max(1d, Bounds.Height);
        var aspect = (float)(width / height);
        var ndcX = (float)(2d * pointer.X / width - 1d);
        var ndcY = (float)(1d - 2d * pointer.Y / height);

        var cameraDirection = Vector3.Normalize(new Vector3(ndcX * aspect, ndcY, 1f));
        var rayDirection = InverseCameraRotation(cameraDirection);
        var rayOrigin = _camera.Target + InverseCameraRotation(new Vector3(0f, 0f, -_camera.Distance));

        var worldMatrices = SceneHierarchyService.GetWorldMatrices(_sceneObjects);
        var hiddenIds = SceneHierarchyService.GetEffectivelyHiddenIds(_sceneObjects);
        var nearestDistance = float.PositiveInfinity;
        var found = false;

        foreach (var item in _sceneObjects)
        {
            if (hiddenIds.Contains(item.Id)) continue;

            var matrix = worldMatrices[item.Id];
            var vertices = item.Mesh.Vertices;
            for (var index = 0; index + 2 < vertices.Count; index += 3)
            {
                var a = Vector3.Transform(vertices[index], matrix);
                var b = Vector3.Transform(vertices[index + 1], matrix);
                var d = Vector3.Transform(vertices[index + 2], matrix);
                if (!IsFinitePoint(a) || !IsFinitePoint(b) || !IsFinitePoint(d))
                    continue;

                if (!MeasurementService.TryIntersectRayTriangle(rayOrigin, rayDirection, a, b, d, out var distance))
                    continue;

                if (distance < 0.1f || distance >= nearestDistance || distance > 40.1f)
                    continue;

                nearestDistance = distance;
                pickedPoint = rayOrigin + rayDirection * distance;
                found = true;
            }
        }

        return found;
    }

    private Vector3 InverseCameraRotation(Vector3 cameraVector)
    {
        var cy = MathF.Cos(_camera.Yaw);
        var sy = MathF.Sin(_camera.Yaw);
        var cp = MathF.Cos(_camera.Pitch);
        var sp = MathF.Sin(_camera.Pitch);

        var unpitchedY = cameraVector.Y * cp + cameraVector.Z * sp;
        var unpitchedZ = -cameraVector.Y * sp + cameraVector.Z * cp;
        return new Vector3(
            cameraVector.X * cy + unpitchedZ * sy,
            unpitchedY,
            -cameraVector.X * sy + unpitchedZ * cy);
    }

    private static bool IsFinitePoint(Vector3 point) =>
        float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z);

    private void TrySelectAt(Point pointer, bool toggle, bool extend)
    {
        if (_sceneObjects.Count == 0) return;
        var width = Math.Max(1, Bounds.Width);
        var height = Math.Max(1, Bounds.Height);
        var aspect = (float)(width / height);
        var bestIndex = -1;
        var bestDistance = 34d * 34d;
        var hiddenIds = SceneHierarchyService.GetEffectivelyHiddenIds(_sceneObjects);
        var lockedIds = SceneHierarchyService.GetEffectivelyLockedIds(_sceneObjects);
        for (var i = 0; i < _sceneObjects.Count; i++)
        {
            if (hiddenIds.Contains(_sceneObjects[i].Id) || lockedIds.Contains(_sceneObjects[i].Id)) continue;
            var position = SceneHierarchyService.GetWorldPosition(_sceneObjects, _sceneObjects[i].Id) - _camera.Target;
            var cy = MathF.Cos(_camera.Yaw);
            var sy = MathF.Sin(_camera.Yaw);
            var cp = MathF.Cos(_camera.Pitch);
            var sp = MathF.Sin(_camera.Pitch);
            var yawX = position.X * cy - position.Z * sy;
            var yawZ = position.X * sy + position.Z * cy;
            var rotatedY = position.Y * cp - yawZ * sp;
            var rotatedZ = position.Y * sp + yawZ * cp;
            var depth = rotatedZ + _camera.Distance;
            if (depth <= 0.1f) continue;
            var ndcX = yawX / (aspect * depth);
            var ndcY = rotatedY / depth;
            var screenX = (ndcX + 1f) * 0.5f * width;
            var screenY = (1f - ndcY) * 0.5f * height;
            var dx = screenX - pointer.X;
            var dy = screenY - pointer.Y;
            var distance = dx * dx + dy * dy;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestIndex = i;
            }
        }
        if (bestIndex < 0)
        {
            if (!toggle && !extend)
            {
                _selectedObjectIndices.Clear();
                _selectedObjectIndex = -1;
                RebuildSceneMesh();
            }
            return;
        }
        if (toggle)
        {
            if (!_selectedObjectIndices.Add(bestIndex)) _selectedObjectIndices.Remove(bestIndex);
            if (_selectedObjectIndices.Count == 0) _selectedObjectIndex = -1;
            else if (!_selectedObjectIndices.Contains(_selectedObjectIndex)) _selectedObjectIndex = _selectedObjectIndices.Max();
        }
        else if (extend)
        {
            _selectedObjectIndices.Add(bestIndex);
            _selectedObjectIndex = bestIndex;
        }
        else
        {
            _selectedObjectIndices.Clear();
            _selectedObjectIndices.Add(bestIndex);
            _selectedObjectIndex = bestIndex;
        }
        RebuildSceneMesh();
    }

    private int[] GetGizmoTargetIndices()
    {
        var targets = new HashSet<int>(_selectedObjectIndices.Where(index => index >= 0 && index < _sceneObjects.Count));
        if (targets.Count == 0 && HasSelection) targets.Add(_selectedObjectIndex);

        var selectedGroups = targets
            .Select(index => _sceneObjects[index].GroupName)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToHashSet(StringComparer.Ordinal);
        if (selectedGroups.Count > 0)
        {
            for (var index = 0; index < _sceneObjects.Count; index++)
                if (_sceneObjects[index].GroupName is { } name && selectedGroups.Contains(name))
                    targets.Add(index);
        }

        return targets.OrderBy(index => index).ToArray();
    }

    private int[] GetTopLevelTransformTargets() => FilterTopLevelTransformTargets(GetGizmoTargetIndices());

    private int[] FilterTopLevelTransformTargets(IEnumerable<int> targetIndices)
    {
        var targets = targetIndices.Distinct().ToArray();
        var targetIds = targets.Select(index => _sceneObjects[index].Id).ToHashSet();
        return targets.Where(index =>
        {
            var parentId = _sceneObjects[index].ParentId;
            while (parentId is { } currentId)
            {
                if (targetIds.Contains(currentId)) return false;
                parentId = _sceneObjects.First(item => item.Id == currentId).ParentId;
            }
            return true;
        }).ToArray();
    }

    private void CaptureGizmoStartTransforms(SceneTransform selectedTransform, Vector3 origin)
    {
        SaveUndoState();
        _gizmoStartTransform = selectedTransform;
        _gizmoStartPosition = origin;
        var targets = GetTopLevelTransformTargets();
        _gizmoStartTransforms = targets.ToDictionary(index => index, index => _sceneObjects[index].Transform);
        _gizmoStartWorldTransforms = targets.ToDictionary(index => index,
            index => SceneHierarchyService.GetWorldTransform(_sceneObjects, _sceneObjects[index].Id));
    }

    private Vector3 WorldDirectionToParentLocal(SceneObject item, Vector3 direction)
    {
        if (item.ParentId is not { } parentId) return direction;
        var parentWorld = SceneHierarchyService.GetWorldMatrix(_sceneObjects, parentId);
        if (!Matrix4x4.Invert(parentWorld, out var inverseParent))
            throw new InvalidOperationException("The parent transform is singular.");
        return Vector3.TransformNormal(direction, inverseParent);
    }

    private void ApplyGizmoDrag(float delta, Point current)
    {
        if (!HasSelection || _gizmoStartTransforms.Count == 0) return;
        var axis = GizmoAxisVector(_gizmoAxis);
        var anchor = _gizmoStartTransform;
        var anchorPosition = anchor.Position;

        if (_gizmoMode == "Move")
        {
            var snappedDelta = GridSnappingEnabled ? GridSnapService.Snap(delta, GridSnapIncrement) : delta;
            var movement = axis * snappedDelta;
            foreach (var (index, start) in _gizmoStartTransforms)
            {
                var localMovement = WorldDirectionToParentLocal(_sceneObjects[index], movement);
                _sceneObjects[index].Transform = start with { Position = start.Position + localMovement };
            }
        }
        else if (_gizmoMode == "Scale")
        {
            var component = Math.Clamp(_gizmoAxis switch
            {
                0 => anchor.Scale.X + delta,
                1 => anchor.Scale.Y + delta,
                _ => anchor.Scale.Z + delta
            }, 0.05f, 20f);
            var desiredScale = _gizmoAxis switch
            {
                0 => new Vector3(component, anchor.Scale.Y, anchor.Scale.Z),
                1 => new Vector3(anchor.Scale.X, component, anchor.Scale.Z),
                _ => new Vector3(anchor.Scale.X, anchor.Scale.Y, component)
            };
            var ratio = desiredScale / anchor.Scale;
            if (_gizmoStartTransforms.Values.Any(start =>
            {
                var nextScale = start.Scale * ratio;
                return nextScale.X < 0.05f || nextScale.Y < 0.05f || nextScale.Z < 0.05f ||
                       nextScale.X > 20f || nextScale.Y > 20f || nextScale.Z > 20f;
            }))
                return;

            foreach (var (index, start) in _gizmoStartWorldTransforms)
            {
                var nextScale = start.Scale * ratio;
                var relative = start.Position - anchorPosition;
                var desiredWorld = start with
                {
                    Position = anchorPosition + relative * ratio,
                    Scale = nextScale
                };
                SceneHierarchyService.SetWorldTransform(_sceneObjects, _sceneObjects[index].Id, desiredWorld);
            }
        }
        else if (_gizmoMode == "Rotate")
        {
            var angle = MathF.Atan2(
                (float)(current.Y - ProjectToScreen(anchorPosition).Y),
                (float)(current.X - ProjectToScreen(anchorPosition).X));
            var degrees = (angle - _gizmoStartAngle) * (180f / MathF.PI);
            var rotation = Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), degrees);
            foreach (var (index, start) in _gizmoStartWorldTransforms)
            {
                var relative = start.Position - anchorPosition;
                var desiredWorld = CoordinateSystemService.ApplyWorldRotation(start, axis, degrees) with
                {
                    Position = anchorPosition + Vector3.Transform(relative, rotation)
                };
                SceneHierarchyService.SetWorldTransform(_sceneObjects, _sceneObjects[index].Id, desiredWorld);
            }
        }

        RebuildSceneMesh();
    }

    private int TryBeginGizmoDrag(Point pointer)
    {
        if (!HasSelection) return -1;
        var targets = GetGizmoTargetIndices();
        var lockedIds = SceneHierarchyService.GetEffectivelyLockedIds(_sceneObjects);
        if (targets.Length == 0 || targets.Any(index => lockedIds.Contains(_sceneObjects[index].Id))) return -1;
        var selectedTransform = SceneHierarchyService.GetWorldTransform(_sceneObjects, _sceneObjects[_selectedObjectIndex].Id);
        var origin = selectedTransform.Position;
        var projectedOrigin = ProjectToScreen(origin);
        if (_gizmoMode == "Rotate")
        {
            var dx = pointer.X - projectedOrigin.X;
            var dy = pointer.Y - projectedOrigin.Y;
            var radius = Math.Sqrt(dx * dx + dy * dy);
            if (radius < 43 || radius > 70) return -1;
            var screenAxis = Math.Abs(dx) > Math.Abs(dy) ? (dy >= 0 ? 2 : 0) : 1;
            CaptureGizmoStartTransforms(selectedTransform, origin);
            _gizmoStartPointer = pointer;
            _gizmoStartAngle = MathF.Atan2((float)dy, (float)dx);
            _gizmoAxis = screenAxis;
            return screenAxis;
        }
        var bestAxis = -1;
        var bestDistance = 13d;
        for (var axis = 0; axis < 3; axis++)
        {
            var projectedEnd = ProjectToScreen(origin + GizmoAxisVector(axis) * 1.6f);
            var dx = projectedEnd.X - projectedOrigin.X;
            var dy = projectedEnd.Y - projectedOrigin.Y;
            var lengthSquared = dx * dx + dy * dy;
            if (lengthSquared < 16) continue;
            var t = Math.Clamp(((pointer.X - projectedOrigin.X) * dx
                              + (pointer.Y - projectedOrigin.Y) * dy) / lengthSquared, 0, 1);
            var closestX = projectedOrigin.X + t * dx;
            var closestY = projectedOrigin.Y + t * dy;
            var distance = Math.Sqrt(Math.Pow(pointer.X - closestX, 2) + Math.Pow(pointer.Y - closestY, 2));
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestAxis = axis;
                var length = Math.Sqrt(lengthSquared);
                _gizmoScreenDirection = new Vector2((float)(dx / length), (float)(dy / length));
                _gizmoWorldPerPixel = 1.6f / (float)length;
            }
        }

        if (bestAxis >= 0)
        {
            CaptureGizmoStartTransforms(selectedTransform, origin);
            _gizmoStartPointer = pointer;
        }
        return bestAxis;
    }

    private void DrawConstructionPlaneOverlay()
    {
        if (_gl is null) return;
        var sourcePlane = _constructionPlacementPlane ?? ActiveWorkPlane?.Geometry;
        if (sourcePlane is not { } plane) return;
        var normalized = ConstructionPlaneService.Create(plane.Origin, plane.Normal);
        var reference = MathF.Abs(normalized.Normal.Z) < 0.9f ? Vector3.UnitZ : Vector3.UnitY;
        var tangentU = Vector3.Normalize(Vector3.Cross(reference, normalized.Normal));
        var tangentV = Vector3.Normalize(Vector3.Cross(normalized.Normal, tangentU));
        var spacing = Math.Clamp(GridSnapIncrement, 0.001f, 10000f);
        var halfExtent = spacing * 10f;
        var vertices = new List<float>(1200);

        for (var i = -10; i <= 10; i++)
        {
            var offset = i * spacing;
            var major = i == 0;
            var red = major ? 0.95f : 0.28f;
            var green = major ? 0.62f : 0.36f;
            var blue = major ? 0.18f : 0.48f;
            AddGizmoLine(vertices,
                normalized.Origin + tangentV * offset - tangentU * halfExtent,
                normalized.Origin + tangentV * offset + tangentU * halfExtent,
                red, green, blue);
            AddGizmoLine(vertices,
                normalized.Origin + tangentU * offset - tangentV * halfExtent,
                normalized.Origin + tangentU * offset + tangentV * halfExtent,
                red, green, blue);
        }

        if (IsConstructionPlacementMode && _constructionPreviewPoint is { } preview)
        {
            var marker = Math.Clamp(spacing * 0.3f, 0.04f, 0.5f);
            AddGizmoLine(vertices, preview - tangentU * marker, preview + tangentU * marker, 0.2f, 1f, 0.65f);
            AddGizmoLine(vertices, preview - tangentV * marker, preview + tangentV * marker, 0.2f, 1f, 0.65f);
            AddGizmoLine(vertices, preview - normalized.Normal * marker, preview + normalized.Normal * marker, 0.2f, 1f, 0.65f);
        }

        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _gizmoVbo);
        var data = vertices.ToArray();
        unsafe
        {
            fixed (float* pointer = data)
                _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), pointer, BufferUsageARB.DynamicDraw);
        }
        _gl.Disable(EnableCap.DepthTest);
        _gl.BindVertexArray(_gizmoVao);
        _gl.LineWidth(1.5f);
        _gl.DrawArrays(PrimitiveType.Lines, 0, (uint)(data.Length / 6));
        _gl.LineWidth(1f);
        _gl.BindVertexArray(_vao);
        _gl.Enable(EnableCap.DepthTest);
    }

    private void DrawDistanceMeasurementOverlay()
    {
        if (_gl is null || _distanceMeasurementPoints.Count == 0) return;

        var vertices = new List<float>(48);
        const float markerSize = 0.08f;
        foreach (var point in _distanceMeasurementPoints)
        {
            AddGizmoLine(vertices, point - Vector3.UnitX * markerSize, point + Vector3.UnitX * markerSize, 1f, 0.78f, 0.12f);
            AddGizmoLine(vertices, point - Vector3.UnitY * markerSize, point + Vector3.UnitY * markerSize, 1f, 0.78f, 0.12f);
            AddGizmoLine(vertices, point - Vector3.UnitZ * markerSize, point + Vector3.UnitZ * markerSize, 1f, 0.78f, 0.12f);
        }

        if (_distanceMeasurementPoints.Count == 2)
            AddGizmoLine(vertices, _distanceMeasurementPoints[0], _distanceMeasurementPoints[1], 0.15f, 0.9f, 1f);

        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _gizmoVbo);
        var data = vertices.ToArray();
        unsafe
        {
            fixed (float* pointer = data)
                _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), pointer, BufferUsageARB.DynamicDraw);
        }
        _gl.Disable(EnableCap.DepthTest);
        _gl.BindVertexArray(_gizmoVao);
        _gl.LineWidth(3f);
        _gl.DrawArrays(PrimitiveType.Lines, 0, (uint)(data.Length / 6));
        _gl.LineWidth(1f);
        _gl.BindVertexArray(_vao);
        _gl.Enable(EnableCap.DepthTest);
    }

    private void DrawTransformGizmo()
    {
        if (_gl is null || !HasSelection) return;
        var origin = Vector3.Transform(Vector3.Zero, SceneHierarchyService.GetWorldMatrix(_sceneObjects, _sceneObjects[_selectedObjectIndex].Id));
        var vertices = new List<float>(720);
        if (_gizmoMode == "Rotate")
        {
            AddGizmoRing(vertices, origin, Vector3.UnitX, 0.95f, 0.25f, 0.22f);
            AddGizmoRing(vertices, origin, Vector3.UnitY, 0.25f, 0.9f, 0.35f);
            AddGizmoRing(vertices, origin, Vector3.UnitZ, 0.2f, 0.55f, 1f);
        }
        else
        {
            var length = _gizmoMode == "Scale" ? 1.6f : 1.6f;
            AddGizmoLine(vertices, origin, origin + GizmoAxisVector(0) * length, 1f, 0.22f, 0.2f);
            AddGizmoLine(vertices, origin, origin + GizmoAxisVector(1) * length, 0.25f, 0.9f, 0.35f);
            AddGizmoLine(vertices, origin, origin + GizmoAxisVector(2) * length, 0.2f, 0.55f, 1f);
        }
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _gizmoVbo);
        var data = vertices.ToArray();
        unsafe
        {
            fixed (float* pointer = data)
                _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(data.Length * sizeof(float)), pointer, BufferUsageARB.DynamicDraw);
        }
        _gl.Disable(EnableCap.DepthTest);
        _gl.BindVertexArray(_gizmoVao);
        _gl.LineWidth(4f);
        _gl.DrawArrays(PrimitiveType.Lines, 0, (uint)(data.Length / 6));
        _gl.LineWidth(1f);
        _gl.BindVertexArray(_vao);
        _gl.Enable(EnableCap.DepthTest);
    }

    private static void AddGizmoRing(List<float> output, Vector3 center, Vector3 normal,
        float red, float green, float blue)
    {
        var u = normal == Vector3.UnitX ? Vector3.UnitY : Vector3.UnitX;
        var v = Vector3.Normalize(Vector3.Cross(normal, u));
        u = Vector3.Normalize(Vector3.Cross(v, normal));
        const int segments = 64;
        const float radius = 0.85f;
        for (var i = 0; i < segments; i++)
        {
            var a = i * (MathF.Tau / segments);
            var b = (i + 1) * (MathF.Tau / segments);
            var start = center + radius * (MathF.Cos(a) * u + MathF.Sin(a) * v);
            var end = center + radius * (MathF.Cos(b) * u + MathF.Sin(b) * v);
            AddGizmoLine(output, start, end, red, green, blue);
        }
    }

    private static void AddGizmoLine(List<float> output, Vector3 start, Vector3 end,
        float red, float green, float blue)
    {
        output.AddRange([start.X, start.Y, start.Z, red, green, blue]);
        output.AddRange([end.X, end.Y, end.Z, red, green, blue]);
    }

    private Point ProjectToScreen(Vector3 position)
    {
        position -= _camera.Target;
        var width = Math.Max(1, Bounds.Width);
        var height = Math.Max(1, Bounds.Height);
        var aspect = (float)(width / height);
        var cy = MathF.Cos(_camera.Yaw);
        var sy = MathF.Sin(_camera.Yaw);
        var cp = MathF.Cos(_camera.Pitch);
        var sp = MathF.Sin(_camera.Pitch);
        var yawX = position.X * cy - position.Z * sy;
        var yawZ = position.X * sy + position.Z * cy;
        var rotatedY = position.Y * cp - yawZ * sp;
        var rotatedZ = position.Y * sp + yawZ * cp;
        var depth = rotatedZ + _camera.Distance;
        if (depth <= 0.1f) return new Point(-10000, -10000);
        var ndcX = yawX / (aspect * depth);
        var ndcY = rotatedY / depth;
        return new Point((ndcX + 1f) * 0.5f * width, (1f - ndcY) * 0.5f * height);
    }

    private static Vector3 AxisVector(int axis) => axis switch
    {
        0 => Vector3.UnitX,
        1 => Vector3.UnitY,
        _ => Vector3.UnitZ
    };

    private void RebuildSceneMesh()
    {
        var activeGroups = _sceneObjects
            .Where(item => !string.IsNullOrWhiteSpace(item.GroupName))
            .Select(item => item.GroupName!)
            .ToHashSet(StringComparer.Ordinal);
        _collapsedGroups.IntersectWith(activeGroups);

        var worldMatrices = SceneHierarchyService.GetWorldMatrices(_sceneObjects);
        var hiddenIds = SceneHierarchyService.GetEffectivelyHiddenIds(_sceneObjects);
        var data = new List<float>();
        for (var i = 0; i < _sceneObjects.Count; i++)
        {
            var item = _sceneObjects[i];
            var matrix = worldMatrices[item.Id];
            if (hiddenIds.Contains(item.Id)) continue;
            var selected = _selectedObjectIndices.Contains(i);
            var color = item.Material.BaseColor;
            if (selected) color = Vector3.Lerp(color, new Vector3(1f, 0.48f, 0.12f), 0.42f);
            for (var vertexIndex = 0; vertexIndex < item.Mesh.Vertices.Count; vertexIndex += 3)
            {
                var a = Vector3.Transform(item.Mesh.Vertices[vertexIndex], matrix);
                var b = Vector3.Transform(item.Mesh.Vertices[vertexIndex + 1], matrix);
                var c = Vector3.Transform(item.Mesh.Vertices[vertexIndex + 2], matrix);
                var cross = Vector3.Cross(b - a, c - a);
                var normal = cross.LengthSquared() > 1e-20f ? Vector3.Normalize(cross) : Vector3.UnitY;
                AddVertex(a, normal); AddVertex(b, normal); AddVertex(c, normal);
            }

            void AddVertex(Vector3 p, Vector3 normal)
            {
                data.Add(p.X); data.Add(p.Y); data.Add(p.Z);
                data.Add(color.X); data.Add(color.Y); data.Add(color.Z);
                data.Add(normal.X); data.Add(normal.Y); data.Add(normal.Z);
                data.Add(item.Material.Metallic);
                data.Add(item.Material.Roughness);
            }
        }
        _pendingMesh = data.ToArray();
        SceneChanged?.Invoke(this, EventArgs.Empty);
        RequestNextFrameRendering();
    }

    private void UploadMesh(float[] vertices)
    {
        if (_gl is null) return;
        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _meshVbo);
        unsafe
        {
            fixed (float* data = vertices)
                _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(vertices.Length * sizeof(float)), data, BufferUsageARB.StaticDraw);
        }
        _meshVertexCount = vertices.Length / 11;
    }

    private static uint CreateProgram(GL gl, string vertexSource, string fragmentSource)
    {
        var vertex = CompileShader(gl, ShaderType.VertexShader, vertexSource);
        var fragment = CompileShader(gl, ShaderType.FragmentShader, fragmentSource);
        var program = gl.CreateProgram();
        gl.AttachShader(program, vertex);
        gl.AttachShader(program, fragment);
        gl.LinkProgram(program);
        gl.GetProgram(program, ProgramPropertyARB.LinkStatus, out var linked);
        var log = gl.GetProgramInfoLog(program);
        gl.DeleteShader(vertex);
        gl.DeleteShader(fragment);
        if (linked == 0)
        {
            gl.DeleteProgram(program);
            throw new InvalidOperationException($"Viewport shader link failed: {log}");
        }
        return program;
    }

    private static uint CompileShader(GL gl, ShaderType type, string source)
    {
        var shader = gl.CreateShader(type);
        gl.ShaderSource(shader, source);
        gl.CompileShader(shader);
        gl.GetShader(shader, ShaderParameterName.CompileStatus, out var compiled);
        if (compiled != 0) return shader;
        var log = gl.GetShaderInfoLog(shader);
        gl.DeleteShader(shader);
        throw new InvalidOperationException($"Viewport shader compilation failed: {log}");
    }

    private static float[] BuildGridVertices()
    {
        var vertices = new List<float>();
        for (var i = -20; i <= 20; i++)
        {
            var color = i == 0 ? new[] { 0.25f, 0.58f, 0.88f } : new[] { 0.22f, 0.27f, 0.34f };
            AddLine(vertices, i, 0, -20, i, 0, 20, color);
            AddLine(vertices, -20, 0, i, 20, 0, i, color);
        }
        return vertices.ToArray();
    }

    private static void AddLine(List<float> output, float x1, float y1, float z1,
        float x2, float y2, float z2, float[] color)
    {
        output.AddRange([x1, y1, z1, color[0], color[1], color[2]]);
        output.AddRange([x2, y2, z2, color[0], color[1], color[2]]);
    }
}
