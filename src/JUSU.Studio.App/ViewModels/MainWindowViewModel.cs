using CommunityToolkit.Mvvm.ComponentModel;

namespace JUSU.Studio.App.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    [ObservableProperty]
    private string activeWorkspace = "Build";

    [ObservableProperty]
    private string projectStatus = "No project open";

    public string[] Workspaces { get; } = ["Build", "Scene", "Print"];
}
