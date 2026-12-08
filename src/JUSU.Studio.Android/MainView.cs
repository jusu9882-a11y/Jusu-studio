using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Button = Avalonia.Controls.Button;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Layout;
using Avalonia.Input;
using JUSU.Studio.Core.Geometry;
using JUSU.Studio.Core.Scene;

namespace JUSU.Studio.Android;

public sealed class MainView : UserControl
{
    private readonly List<SceneObject> _objects = [];
    private readonly StackPanel _objectList = new() { Spacing = 6 };
    private readonly MeshPreviewControl _preview = new();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _selectedName = new() { FontSize = 16, FontWeight = FontWeight.SemiBold };
    private readonly Border _buildPanel;
    private readonly Border _scenePanel;
    private readonly Border _printPanel;
    private readonly List<Button> _navigationButtons = [];
    private SceneObject? _selected;
    private int _nextObject = 1;

    public MainView()
    {
        _buildPanel = CreateBuildPanel();
        _scenePanel = CreateScenePanel();
        _printPanel = CreatePrintPanel();

        var root = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"),
            Background = Brush("#111827")
        };

        var header = new StackPanel
        {
            Margin = new Thickness(18, 18, 18, 10),
            Spacing = 3
        };
        header.Children.Add(new TextBlock
        {
            Text = "JUSU STUDIO",
            FontSize = 22,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White
        });
        header.Children.Add(new TextBlock
        {
            Text = "CREATE  ·  DESIGN  ·  BUILD  ·  PRINT",
            FontSize = 10,
            Foreground = Brush("#AAB3C5")
        });
        root.Children.Add(header);

        var navigation = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*"),
            Margin = new Thickness(14, 0, 14, 12)
        };
        navigation.Children.Add(NavButton("Build", 0, "Build"));
        navigation.Children.Add(NavButton("Scene", 1, "Scene"));
        navigation.Children.Add(NavButton("Print", 2, "Print"));
        Grid.SetRow(navigation, 1);
        root.Children.Add(navigation);

        var content = new Grid { Margin = new Thickness(14, 0, 14, 8) };
        content.Children.Add(_buildPanel);
        content.Children.Add(_scenePanel);
        content.Children.Add(_printPanel);
        Grid.SetRow(content, 2);
        root.Children.Add(content);

        var footer = new Border
        {
            Background = Brush("#1F2937"),
            Padding = new Thickness(14, 10),
            Child = new TextBlock
            {
                Text = "POWERED BY JUSU TECH TEAM",
                FontSize = 10,
                Foreground = Brush("#AAB3C5"),
                HorizontalAlignment = HorizontalAlignment.Center
            }
        };
        Grid.SetRow(footer, 3);
        root.Children.Add(footer);

        Content = root;
        AddObject("Cube", PrimitiveFactory.CreateCube());
        ShowWorkspace("Build");
    }

    private Border CreateBuildPanel()
    {
        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(SectionTitle("3D WORKSPACE"));
        stack.Children.Add(new Border
        {
            Height = 220,
            Background = Brush("#0B1220"),
            BorderBrush = Brush("#334155"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(8),
            Child = _preview
        });

        var viewTools = new UniformGrid { Columns = 3 };
        viewTools.Children.Add(ActionButton("− Zoom", _preview.ZoomOut));
        viewTools.Children.Add(ActionButton("Reset view", _preview.ResetView));
        viewTools.Children.Add(ActionButton("+ Zoom", _preview.ZoomIn));
        stack.Children.Add(viewTools);
        stack.Children.Add(new TextBlock
        {
            Text = "Drag across the preview to rotate the model. Use the controls to zoom or reset the camera.",
            Foreground = Brush("#94A3B8"),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        });
        stack.Children.Add(new TextBlock
        {
            Text = "Add a primitive",
            Foreground = Brush("#D7DFEC"),
            FontWeight = FontWeight.SemiBold
        });
        var buttons = new UniformGrid { Columns = 2 };
        buttons.Children.Add(ActionButton("＋ Cube", () => AddObject("Cube", PrimitiveFactory.CreateCube())));
        buttons.Children.Add(ActionButton("＋ Sphere", () => AddObject("Sphere", PrimitiveFactory.CreateUvSphere())));
        buttons.Children.Add(ActionButton("＋ Cylinder", () => AddObject("Cylinder", PrimitiveFactory.CreateCylinder())));
        buttons.Children.Add(ActionButton("＋ Plane", () => AddObject("Plane", PrimitiveFactory.CreatePlane())));
        stack.Children.Add(buttons);
        stack.Children.Add(_selectedName);
        stack.Children.Add(new TextBlock
        {
            Text = "Select and position objects in the Scene workspace.",
            Foreground = Brush("#94A3B8"),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        });
        return Panel(new ScrollViewer { Content = stack });
    }

    private Border CreateScenePanel()
    {
        var stack = new StackPanel { Spacing = 10 };
        stack.Children.Add(SectionTitle("SCENE HIERARCHY"));
        stack.Children.Add(new TextBlock
        {
            Text = "Select an object below. Changes are applied to the shared scene object.",
            Foreground = Brush("#94A3B8"),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        });
        stack.Children.Add(_objectList);
        stack.Children.Add(SectionTitle("POSITION"));
        var transforms = new UniformGrid { Columns = 3 };
        transforms.Children.Add(ActionButton("X −", () => MoveSelected(new Vector3(-0.1f, 0, 0))));
        transforms.Children.Add(ActionButton("Y +", () => MoveSelected(new Vector3(0, 0.1f, 0))));
        transforms.Children.Add(ActionButton("X +", () => MoveSelected(new Vector3(0.1f, 0, 0))));
        transforms.Children.Add(ActionButton("Z −", () => MoveSelected(new Vector3(0, 0, -0.1f))));
        transforms.Children.Add(ActionButton("Reset", ResetSelected));
        transforms.Children.Add(ActionButton("Z +", () => MoveSelected(new Vector3(0, 0, 0.1f))));
        stack.Children.Add(transforms);
        stack.Children.Add(_status);
        return Panel(new ScrollViewer { Content = stack });
    }

    private Border CreatePrintPanel()
    {
        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(SectionTitle("PRINT WORKSPACE"));
        stack.Children.Add(new TextBlock
        {
            Text = "Prepare a model for FDM printing. The mobile slicing workflow is being connected to the shared slicer engine.",
            Foreground = Brush("#CBD5E1"),
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(new Border
        {
            Background = Brush("#172554"),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12),
            Child = new TextBlock
            {
                Text = "Preview milestone: model editing is available. Slicing settings, printer profiles, G-code preview, and export are not available yet.",
                Foreground = Brush("#BFDBFE"),
                TextWrapping = TextWrapping.Wrap
            }
        });
        stack.Children.Add(new TextBlock
        {
            Text = "These controls will be enabled when the mobile slicer is connected and validated. No print file is generated by this screen yet.",
            Foreground = Brush("#94A3B8"),
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12
        });
        return Panel(new ScrollViewer { Content = stack });
    }

    private void AddObject(string name, MeshData mesh)
    {
        var item = new SceneObject($"{name} {_nextObject++}", mesh);
        _objects.Add(item);
        SelectObject(item);
        RefreshObjectList();
        _status.Text = $"{item.Name} added to the scene.";
    }

    private void SelectObject(SceneObject item)
    {
        _selected = item;
        _preview.Mesh = item.Mesh;
        _preview.Offset = item.Transform.Position;
        _preview.InvalidateVisual();
        _selectedName.Text = item.Name;
        _status.Text = $"Selected {item.Name} · {item.Mesh.Vertices.Count / 3} triangles";
        RefreshObjectList();
    }

    private void RefreshObjectList()
    {
        _objectList.Children.Clear();
        foreach (var item in _objects)
        {
            var captured = item;
            var button = ActionButton(
                item.Name == _selected?.Name ? $"●  {item.Name}" : item.Name,
                () => SelectObject(captured));
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            _objectList.Children.Add(button);
        }
    }

    private void MoveSelected(Vector3 delta)
    {
        if (_selected is null) return;
        _selected.Transform = _selected.Transform with
        {
            Position = _selected.Transform.Position + delta
        };
        _preview.Offset = _selected.Transform.Position;
        _preview.InvalidateVisual();
        _status.Text = $"{_selected.Name} position: {_selected.Transform.Position}";
    }

    private void ResetSelected()
    {
        if (_selected is null) return;
        _selected.Transform = new SceneTransform();
        _preview.Offset = Vector3.Zero;
        _preview.InvalidateVisual();
        _status.Text = $"{_selected.Name} transform reset.";
    }

    private void ShowWorkspace(string workspace)
    {
        _buildPanel.IsVisible = workspace == "Build";
        _scenePanel.IsVisible = workspace == "Scene";
        _printPanel.IsVisible = workspace == "Print";

        for (var i = 0; i < _navigationButtons.Count; i++)
        {
            var selected = (i == 0 && workspace == "Build")
                || (i == 1 && workspace == "Scene")
                || (i == 2 && workspace == "Print");
            _navigationButtons[i].Background = Brush(selected ? "#4F46E5" : "#263449");
            _navigationButtons[i].FontWeight = selected ? FontWeight.Bold : FontWeight.Normal;
        }
    }

    private Button NavButton(string title, int column, string workspace)
    {
        var button = ActionButton(title, () => ShowWorkspace(workspace));
        Grid.SetColumn(button, column);
        _navigationButtons.Add(button);
        return button;
    }

    private static Button ActionButton(string title, Action action)
    {
        var button = new Button
        {
            Content = title,
            Margin = new Thickness(3),
            MinHeight = 44,
            Background = Brush("#263449"),
            Foreground = Brushes.White,
            CornerRadius = new CornerRadius(9)
        };
        button.Click += (_, _) => action();
        return button;
    }

    private static Border Panel(Control child) => new()
    {
        Background = Brush("#182334"),
        CornerRadius = new CornerRadius(14),
        Padding = new Thickness(12),
        Child = child
    };

    private static TextBlock SectionTitle(string title) => new()
    {
        Text = title,
        FontSize = 13,
        FontWeight = FontWeight.Bold,
        Foreground = Brush("#A5B4FC")
    };

    private static SolidColorBrush Brush(string color) => new(Color.Parse(color));
}

public sealed class MeshPreviewControl : Control
{
    private MeshData? _mesh;
    private Point? _lastPointerPosition;
    private double _yaw = -0.55;
    private double _pitch = 0.35;
    private double _zoom = 0.62;

    public MeshData? Mesh
    {
        get => _mesh;
        set { _mesh = value; InvalidateVisual(); }
    }

    public Vector3 Offset { get; set; }

    public MeshPreviewControl()
    {
        ClipToBounds = true;
        PointerPressed += OnPointerPressed;
        PointerMoved += OnPointerMoved;
        PointerReleased += OnPointerReleased;
        PointerWheelChanged += OnPointerWheelChanged;
    }

    public void ZoomIn()
    {
        _zoom = Math.Min(1.25, _zoom + 0.08);
        InvalidateVisual();
    }

    public void ZoomOut()
    {
        _zoom = Math.Max(0.18, _zoom - 0.08);
        InvalidateVisual();
    }

    public void ResetView()
    {
        _yaw = -0.55;
        _pitch = 0.35;
        _zoom = 0.62;
        InvalidateVisual();
    }

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _lastPointerPosition = e.GetPosition(this);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private void OnPointerMoved(object? sender, PointerEventArgs e)
    {
        if (_lastPointerPosition is not Point previous) return;
        var current = e.GetPosition(this);
        _yaw += (current.X - previous.X) * 0.012;
        _pitch = Math.Clamp(_pitch + (current.Y - previous.Y) * 0.012, -1.35, 1.35);
        _lastPointerPosition = current;
        InvalidateVisual();
        e.Handled = true;
    }

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        _lastPointerPosition = null;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void OnPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        _zoom = Math.Clamp(_zoom + e.Delta.Y * 0.05, 0.18, 1.25);
        InvalidateVisual();
        e.Handled = true;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = Bounds;
        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        var center = new Point(bounds.Width / 2, bounds.Height / 2);
        var scale = Math.Min(bounds.Width, bounds.Height) * _zoom;
        var gridPen = new Pen(Brush("#26364B"), 1);
        for (var i = -3; i <= 3; i++)
        {
            var p = center.X + i * scale / 4;
            context.DrawLine(gridPen, new Point(p, center.Y - scale / 2), new Point(p, center.Y + scale / 2));
            var q = center.Y + i * scale / 4;
            context.DrawLine(gridPen, new Point(center.X - scale / 2, q), new Point(center.X + scale / 2, q));
        }

        if (Mesh is null) return;
        var vertices = Mesh.Vertices;
        var pen = new Pen(Brush("#60A5FA"), 1.6);
        for (var i = 0; i + 2 < vertices.Count; i += 3)
        {
            var a = Project(vertices[i] + Offset, center, scale);
            var b = Project(vertices[i + 1] + Offset, center, scale);
            var c = Project(vertices[i + 2] + Offset, center, scale);
            context.DrawLine(pen, a, b);
            context.DrawLine(pen, b, c);
            context.DrawLine(pen, c, a);
        }
    }

    private Point Project(Vector3 v, Point center, double scale)
    {
        var cosYaw = Math.Cos(_yaw);
        var sinYaw = Math.Sin(_yaw);
        var x = v.X * cosYaw - v.Z * sinYaw;
        var z = v.X * sinYaw + v.Z * cosYaw;
        var cosPitch = Math.Cos(_pitch);
        var sinPitch = Math.Sin(_pitch);
        var y = v.Y * cosPitch - z * sinPitch;
        var depth = v.Y * sinPitch + z * cosPitch;
        return new Point(center.X + (x - depth * 0.12) * scale,
            center.Y - y * scale);
    }

    private static SolidColorBrush Brush(string color) => new(Color.Parse(color));
}
