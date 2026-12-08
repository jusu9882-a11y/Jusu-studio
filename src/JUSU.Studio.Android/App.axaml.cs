using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Markup.Xaml;
using Application = Avalonia.Application;

namespace JUSU.Studio.Android;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            try
            {
                singleView.MainView = new MainView();
            }
            catch (Exception exception)
            {
                // Keep the process alive and expose the real startup failure on-device.
                global::Android.Util.Log.Error("JUSUStudioStartup", exception.ToString());
                singleView.MainView = new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#111827")),
                    Padding = new Thickness(20),
                    Child = new ScrollViewer
                    {
                        Content = new TextBlock
                        {
                            Text = "JUSU Studio could not finish starting. Please send this diagnostic to JUSU TECH TEAM:\n\n" + exception,
                            TextWrapping = TextWrapping.Wrap,
                            Foreground = Brushes.White,
                            FontSize = 13
                        }
                    }
                };
            }
        }

        base.OnFrameworkInitializationCompleted();
    }
}
