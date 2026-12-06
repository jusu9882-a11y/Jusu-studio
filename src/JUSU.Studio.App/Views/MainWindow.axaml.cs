using Avalonia.Controls;
using Avalonia.Interactivity;
using JUSU.Studio.App.ViewModels;

namespace JUSU.Studio.App.Views;

public partial class MainWindow : Window
{
    public MainWindow() => InitializeComponent();

    private MainWindowViewModel? ViewModel => DataContext as MainWindowViewModel;

    private void Workspace_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: string workspace })
            ViewModel?.SetWorkspace(workspace);
    }

    private void AddCube_Click(object? sender, RoutedEventArgs e) => ViewModel?.AddCube();
    private void DeleteSelected_Click(object? sender, RoutedEventArgs e) => ViewModel?.DeleteSelected();
    private void Undo_Click(object? sender, RoutedEventArgs e) => ViewModel?.Undo();
    private void Redo_Click(object? sender, RoutedEventArgs e) => ViewModel?.Redo();
    private void ApplyTool_Click(object? sender, RoutedEventArgs e) => ViewModel?.ApplyToolStep();

    private void Tool_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { CommandParameter: string tool })
            ViewModel?.SetTool(tool);
    }
}
