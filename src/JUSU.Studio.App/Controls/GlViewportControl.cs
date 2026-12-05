using Avalonia;
using Avalonia.Input;
using Avalonia.OpenGL;
using Avalonia.OpenGL.Controls;
using Silk.NET.OpenGL;\nusing System.Numerics;\nusing JUSU.Studio.Core.Geometry;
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
    private uint _vbo;\n    private uint _meshVbo;
    private uint _meshVao;
    private readonly List<float> _meshVertices = [];\n    private int _meshVertexCount;\n    private float[]? _pendingMesh;\n    private readonly List<MeshData> _meshes = [];
    private int _yawLocation;
    private int _pitchLocation;
    private int _distanceLocation;
    private int _aspectLocation;
    private bool _dragging;
    private Point _lastPointer;
    private readonly OrbitCamera _camera = new();

    private static readonly float[] GridVertices = BuildGridVertices();

    private const string VertexShader = """
        #version 330 core
        layout (location = 0) in vec3 aPosition;
        layout (location = 1) in vec3 aColor;
        uniform float uYaw;
        uniform float uPitch;
        uniform float uDistance;
        uniform float uAspect;
        out vec3 vColor;
        void main()
        {
            float cy = cos(uYaw);
            float sy = sin(uYaw);
            float cp = cos(uPitch);
            float sp = sin(uPitch);
            vec3 yawed = vec3(aPosition.x * cy - aPosition.z * sy,
                              aPosition.y,
                              aPosition.x * sy + aPosition.z * cy);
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
        }
        """;

    private const string FragmentShader = """
        #version 330 core
        in vec3 vColor;
        out vec4 FragColor;
        void main() { FragColor = vec4(vColor, 1.0); }
        """;

    protected override void OnOpenGlInit(GlInterface gl)
    {
        _gl = GL.GetApi(gl.GetProcAddress);
        _gl.Enable(EnableCap.DepthTest);
        _program = CreateProgram(_gl, VertexShader, FragmentShader);
        _vao = _gl.GenVertexArray();
        _vbo = _gl.GenBuffer();\n        _meshVbo = _gl.GenBuffer();
        _meshVao = _gl.GenVertexArray();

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
            _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 6 * sizeof(float), (void*)0);
            _gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, 6 * sizeof(float), (void*)(3 * sizeof(float)));
        }
        _gl.BindVertexArray(_vao);

        _yawLocation = _gl.GetUniformLocation(_program, "uYaw");
        _pitchLocation = _gl.GetUniformLocation(_program, "uPitch");
        _distanceLocation = _gl.GetUniformLocation(_program, "uDistance");
        _aspectLocation = _gl.GetUniformLocation(_program, "uAspect");
    }

    protected override void OnOpenGlDeinit(GlInterface gl)
    {
        if (_gl is null) return;
        _gl.DeleteBuffer(_vbo);\n        _gl.DeleteBuffer(_meshVbo);
        _gl.DeleteVertexArray(_meshVao);
        _gl.DeleteVertexArray(_vao);
        _gl.DeleteProgram(_program);
        _gl.Dispose();
        _gl = null;
    }

    protected override void OnOpenGlLost()
    {
        _gl = null;
        _program = _vao = _vbo = _meshVbo = _meshVao = 0;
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
        _gl.Uniform1(_aspectLocation, (float)width / height);
        _gl.BindVertexArray(_vao);
        _gl.DrawArrays(PrimitiveType.Lines, 0, (uint)(GridVertices.Length / 6));\n\n        if (_pendingMesh is not null)\n        {\n            UploadMesh(_pendingMesh);\n            _pendingMesh = null;\n        }\n        if (_meshVertexCount > 0)\n        {\n            _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _meshVbo);\n            _gl.EnableVertexAttribArray(0);\n            unsafe\n            {\n                _gl.VertexAttribPointer(0, 3, VertexAttribPointerType.Float, false, 6 * sizeof(float), (void*)0);\n                _gl.EnableVertexAttribArray(1);\n                _gl.VertexAttribPointer(1, 3, VertexAttribPointerType.Float, false, 6 * sizeof(float), (void*)(3 * sizeof(float)));\n            }\n            _gl.DrawArrays(PrimitiveType.Triangles, 0, (uint)_meshVertexCount);\n        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            _dragging = true;
            _lastPointer = e.GetPosition(this);
            e.Pointer.Capture(this);
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_dragging) return;
        var current = e.GetPosition(this);
        _camera.Orbit((float)(current.X - _lastPointer.X), (float)(current.Y - _lastPointer.Y));
        _lastPointer = current;
        RequestNextFrameRendering();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        _camera.Zoom((float)e.Delta.Y);
        RequestNextFrameRendering();
        e.Handled = true;
    }

    public void AddCube()\n    {\n        var mesh = PrimitiveFactory.CreateCube();\n        _meshes.Add(mesh);\n        var data = new List<float>(mesh.Vertices.Count * 6);\n        foreach (var p in mesh.Vertices)\n        {\n            data.Add(p.X); data.Add(p.Y); data.Add(p.Z);\n            data.Add(0.28f); data.Add(0.68f); data.Add(0.88f);\n        }\n        _meshVertices.AddRange(data);
        _pendingMesh = _meshVertices.ToArray();\n        RequestNextFrameRendering();\n    }\n\n    private void UploadMesh(float[] vertices)\n    {\n        if (_gl is null) return;\n        _gl.BindBuffer(BufferTargetARB.ArrayBuffer, _meshVbo);\n        unsafe\n        {\n            fixed (float* data = vertices)\n                _gl.BufferData(BufferTargetARB.ArrayBuffer, (nuint)(vertices.Length * sizeof(float)), data, BufferUsageARB.StaticDraw);\n        }\n        _meshVertexCount = vertices.Length / 6;\n    }\n\n    private static uint CreateProgram(GL gl, string vertexSource, string fragmentSource)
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
