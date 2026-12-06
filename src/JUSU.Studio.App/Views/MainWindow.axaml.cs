using Avalonia.Controls;
using Avalonia.Interactivity;
using JUSU.Studio.App.ViewModels;

namespace JUSU.Studio.App.Views;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    private void AddCube_Click(object? sender, RoutedEventArgs e) => Viewport.AddCube();\n\n    private void Workspace_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: string workspace } && DataContext is MainWindowViewModel viewModel)
            viewModel.ActiveWorkspace = workspace;
    }
}
