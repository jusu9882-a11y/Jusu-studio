using Avalonia.Controls;
using Avalonia.Interactivity;
using JUSU.Studio.App.ViewModels;
using System.Numerics;

namespace JUSU.Studio.App.Views;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    private void RefreshObjectSelector()
    {
        ObjectSelector.ItemsSource = Viewport.ObjectNames;
        ObjectSelector.SelectedIndex = Viewport.SelectedObjectIndex;
    }

    private void Undo_Click(object? sender, RoutedEventArgs e) { Viewport.Undo(); RefreshObjectSelector(); }
    private void Redo_Click(object? sender, RoutedEventArgs e) { Viewport.Redo(); RefreshObjectSelector(); }
    private void Duplicate_Click(object? sender, RoutedEventArgs e) { Viewport.DuplicateSelected(); RefreshObjectSelector(); }
    private void Delete_Click(object? sender, RoutedEventArgs e) { Viewport.DeleteSelected(); RefreshObjectSelector(); }

    private void AddCube_Click(object? sender, RoutedEventArgs e) { Viewport.AddCube(); RefreshObjectSelector(); }
    private void AddSphere_Click(object? sender, RoutedEventArgs e) { Viewport.AddSphere(); RefreshObjectSelector(); }
    private void AddCylinder_Click(object? sender, RoutedEventArgs e) { Viewport.AddCylinder(); RefreshObjectSelector(); }
    private void AddPlane_Click(object? sender, RoutedEventArgs e) { Viewport.AddPlane(); RefreshObjectSelector(); }

    private void ObjectSelector_SelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        Viewport.SelectObject(ObjectSelector.SelectedIndex);

    private void Transform_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: string direction })
            Viewport.MoveSelected(direction == "left" ? new Vector3(-0.1f, 0, 0) : new Vector3(0.1f, 0, 0));
    }

    private void Rotate_Click(object? sender, RoutedEventArgs e) => Viewport.RotateSelected(new Vector3(0, 15, 0));
    private void ScaleUp_Click(object? sender, RoutedEventArgs e) => Viewport.ScaleSelected(1.1f);
    private void ScaleDown_Click(object? sender, RoutedEventArgs e) => Viewport.ScaleSelected(0.9f);

    private void Workspace_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: string workspace } && DataContext is MainWindowViewModel viewModel)
            viewModel.ActiveWorkspace = workspace;
    }
}
