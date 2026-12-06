using Avalonia.Controls;
using Avalonia.Interactivity;
using JUSU.Studio.App.ViewModels;

namespace JUSU.Studio.App.Views;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    private void AddCube_Click(object? sender, RoutedEventArgs e) => Viewport.AddCube();
    private void AddSphere_Click(object? sender, RoutedEventArgs e) => Viewport.AddSphere();
    private void AddCylinder_Click(object? sender, RoutedEventArgs e) => Viewport.AddCylinder();
    private void AddPlane_Click(object? sender, RoutedEventArgs e) => Viewport.AddPlane();
    private void AddSphere_Click(object? sender, RoutedEventArgs e) => Viewport.AddSphere();
    private void AddCylinder_Click(object? sender, RoutedEventArgs e) => Viewport.AddCylinder();
    private void AddPlane_Click(object? sender, RoutedEventArgs e) => Viewport.AddPlane();

    private void Workspace_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: string workspace } && DataContext is MainWindowViewModel viewModel)
            viewModel.ActiveWorkspace = workspace;
    }
}
