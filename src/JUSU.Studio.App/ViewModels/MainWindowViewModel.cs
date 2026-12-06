using System.Collections.ObjectModel;
using System.Numerics;
using CommunityToolkit.Mvvm.ComponentModel;

namespace JUSU.Studio.App.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly Stack<HistoryEntry> _undo = new();
    private readonly Stack<HistoryEntry> _redo = new();
    private int _cubeNumber = 1;

    [ObservableProperty] private string activeWorkspace = "Scene";
    [ObservableProperty] private string projectStatus = "Untitled scene";
    [ObservableProperty] private SceneItem? selectedObject;
    [ObservableProperty] private string activeTool = "Move";
    [ObservableProperty] private string historyStatus = "Ready";

    public ObservableCollection<SceneItem> Objects { get; } = [];

    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public string SelectionStatus => SelectedObject is null ? "Nothing selected" : $"Selected: {SelectedObject.Name}";
    public bool HasSelection => SelectedObject is not null;
    public string ObjectCountLabel => $"{Objects.Count} object(s)";

    public MainWindowViewModel()
    {
        AddCube();
    }

    partial void OnSelectedObjectChanged(SceneItem? value)
    {
        OnPropertyChanged(nameof(SelectionStatus));
        OnPropertyChanged(nameof(HasSelection));
    }

    public void SetWorkspace(string workspace) => ActiveWorkspace = workspace;

    public void SetTool(string tool)
    {
        if (tool is "Move" or "Rotate" or "Scale")
            ActiveTool = tool;
    }

    public void AddCube()
    {
        var item = new SceneItem($"Cube {_cubeNumber++}", "Cube");
        Objects.Add(item);
        SelectedObject = item;
        Push(new HistoryEntry($"Add {item.Name}",
            () => { Objects.Remove(item); SelectedObject = Objects.LastOrDefault(); RefreshCounts(); },
            () => { Objects.Add(item); SelectedObject = item; RefreshCounts(); }));
        RefreshCounts();
    }

    public void DeleteSelected()
    {
        if (SelectedObject is not { } item) return;
        var index = Objects.IndexOf(item);
        Objects.Remove(item);
        SelectedObject = Objects.ElementAtOrDefault(Math.Min(index, Objects.Count - 1));
        Push(new HistoryEntry($"Delete {item.Name}",
            () => { Objects.Insert(Math.Clamp(index, 0, Objects.Count), item); SelectedObject = item; RefreshCounts(); },
            () => { Objects.Remove(item); SelectedObject = Objects.LastOrDefault(); RefreshCounts(); }));
        RefreshCounts();
    }

    public void ApplyToolStep()
    {
        if (SelectedObject is not { } item) return;
        var before = item.Transform;
        var after = ActiveTool switch
        {
            "Move" => before with { Position = before.Position + new Vector3(0.5f, 0f, 0f) },
            "Rotate" => before with { Rotation = before.Rotation + new Vector3(0f, 15f, 0f) },
            "Scale" => before with { Scale = before.Scale + new Vector3(0.1f, 0.1f, 0.1f) },
            _ => before
        };
        if (after == before) return;
        item.Transform = after;
        Push(new HistoryEntry($"{ActiveTool} {item.Name}",
            () => item.Transform = before,
            () => item.Transform = after));
        HistoryStatus = $"{ActiveTool}: {item.Name}";
    }

    public void Undo()
    {
        if (!_undo.TryPop(out var entry)) return;
        entry.Undo();
        _redo.Push(entry);
        HistoryStatus = $"Undid: {entry.Description}";
        RefreshCounts();
    }

    public void Redo()
    {
        if (!_redo.TryPop(out var entry)) return;
        entry.Redo();
        _undo.Push(entry);
        HistoryStatus = $"Redid: {entry.Description}";
        RefreshCounts();
    }

    private void Push(HistoryEntry entry)
    {
        _undo.Push(entry);
        _redo.Clear();
        HistoryStatus = entry.Description;
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
    }

    private void RefreshCounts()
    {
        OnPropertyChanged(nameof(ObjectCountLabel));
        OnPropertyChanged(nameof(CanUndo));
        OnPropertyChanged(nameof(CanRedo));
        OnPropertyChanged(nameof(SelectionStatus));
    }

    private sealed record HistoryEntry(string Description, Action Undo, Action Redo);
}

public readonly record struct SceneTransform(Vector3 Position, Vector3 Rotation, Vector3 Scale)
{
    public static SceneTransform Identity => new(Vector3.Zero, Vector3.Zero, Vector3.One);
}

public sealed partial class SceneItem : ObservableObject
{
    [ObservableProperty] private string name;
    [ObservableProperty] private string primitive;
    [ObservableProperty] private SceneTransform transform = SceneTransform.Identity;

    public Guid Id { get; } = Guid.NewGuid();
    public string TransformSummary =>
        $"Position  {Transform.Position.X:0.0}, {Transform.Position.Y:0.0}, {Transform.Position.Z:0.0}\n" +
        $"Rotation  {Transform.Rotation.X:0.0}, {Transform.Rotation.Y:0.0}, {Transform.Rotation.Z:0.0}\n" +
        $"Scale       {Transform.Scale.X:0.0}, {Transform.Scale.Y:0.0}, {Transform.Scale.Z:0.0}";

    public SceneItem(string name, string primitive)
    {
        this.name = name;
        this.primitive = primitive;
    }

    partial void OnTransformChanged(SceneTransform value) => OnPropertyChanged(nameof(TransformSummary));
}
