using Avalonia.Controls;
using Avalonia.Interactivity;
using JUSU.Studio.App.ViewModels;\nusing System.Numerics;

namespace JUSU.Studio.App.Views;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    private void RefreshObjectSelector()\n    {\n        ObjectSelector.ItemsSource = Viewport.ObjectNames;\n        ObjectSelector.SelectedIndex = Viewport.ObjectNames.Count - 1;\n    }\n\n    private void AddCube_Click(object? sender, RoutedEventArgs e) { Viewport.AddCube(); RefreshObjectSelector(); }
    private void AddSphere_Click(object? sender, RoutedEventArgs e) { Viewport.AddSphere(); RefreshObjectSelector(); }
    private void AddCylinder_Click(object? sender, RoutedEventArgs e) { Viewport.AddCylinder(); RefreshObjectSelector(); }
    private void AddPlane_Click(object? sender, RoutedEventArgs e) { Viewport.AddPlane(); RefreshObjectSelector(); }\n\n    private void ObjectSelector_SelectionChanged(object? sender, SelectionChangedEventArgs e) =>\n        Viewport.SelectObject(ObjectSelector.SelectedIndex);\n\n    private void Transform_Click(object? sender, RoutedEventArgs e)\n    {\n        if (sender is Button { CommandParameter: string direction })\n            Viewport.MoveSelected(direction == "left" ? new Vector3(-0.1f, 0, 0) : new Vector3(0.1f, 0, 0));\n    }\n\n    private void Rotate_Click(object? sender, RoutedEventArgs e) => Viewport.RotateSelected(new Vector3(0, 15, 0));\n    private void ScaleUp_Click(object? sender, RoutedEventArgs e) => Viewport.ScaleSelected(1.1f);\n    private void ScaleDown_Click(object? sender, RoutedEventArgs e) => Viewport.ScaleSelected(0.9f);

    private void Workspace_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: string workspace } && DataContext is MainWindowViewModel viewModel)
            viewModel.ActiveWorkspace = workspace;
    }
}
