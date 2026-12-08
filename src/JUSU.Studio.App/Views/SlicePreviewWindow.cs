using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using JUSU.Studio.App.Controls;
using JUSU.Studio.Slicer.Slicing;

namespace JUSU.Studio.App.Views;

/// <summary>Layer-by-layer inspection of the generated slice paths before G-code export.</summary>
public sealed class SlicePreviewWindow : Window
{
    private readonly SlicePreviewControl _preview = new();
    private readonly TextBlock _layerLabel = new();
    private readonly Slider _layerSlider;
    private readonly SliceResult _result;

    public SlicePreviewWindow(SliceResult result, PrintProfile profile)
    {
        _result = result ?? throw new ArgumentNullException(nameof(result));
        ArgumentNullException.ThrowIfNull(profile);
        Title = "JUSU Studio — Slicing Preview";
        Width = 1000;
        Height = 760;
        MinWidth = 680;
        MinHeight = 520;
        Background = new SolidColorBrush(Color.Parse("#202432"));

        _layerSlider = new Slider
        {
            Minimum = 0,
            Maximum = Math.Max(0, result.Layers.Count - 1),
            Value = 0,
            IsSnapToTickEnabled = true,
            TickFrequency = 1
        };
        _layerSlider.PropertyChanged += (_, args) =>
        {
            if (args.Property.Name == "Value") UpdateLayer();
        };
        _preview.SetSlice(result, 0);

        var heading = new TextBlock
        {
            Text = "SLICE PREVIEW",
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.White
        };
        var subtitle = new TextBlock
        {
            Text = "Inspect generated perimeter and infill paths before exporting G-code.",
            Foreground = new SolidColorBrush(Color.Parse("#AAB3C5"))
        };
        var legend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18 };
        legend.Children.Add(LegendItem("#F2A65A", "Perimeter"));
        legend.Children.Add(LegendItem("#62C7B5", "Sparse infill"));
        legend.Children.Add(LegendItem("#A78BFA", "Solid skin"));
        legend.Children.Add(LegendItem("#667085", "Build plate"));

        var stats = new TextBlock
        {
            Text = $"Layers: {result.Layers.Count:N0}    Model: {result.ModelWidth:F1} × {result.ModelDepth:F1} × {result.ModelHeight:F1} mm    " +
                   $"Filament: {result.FilamentLengthMm / 1000f:F2} m    Estimate: {TimeSpan.FromSeconds(result.EstimatedTimeSeconds):h\\:mm\\:ss}",
            Foreground = new SolidColorBrush(Color.Parse("#D5DBE7")),
            TextWrapping = TextWrapping.Wrap
        };

        var footer = new StackPanel { Spacing = 8, Margin = new Thickness(18) };
        footer.Children.Add(_layerLabel);
        footer.Children.Add(_layerSlider);
        footer.Children.Add(legend);
        footer.Children.Add(stats);

        var root = new DockPanel { LastChildFill = true, Margin = new Thickness(18) };
        DockPanel.SetDock(heading, Dock.Top);
        DockPanel.SetDock(subtitle, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        root.Children.Add(subtitle);
        root.Children.Add(heading);
        root.Children.Add(_preview);
        Content = root;
        UpdateLayer();
    }

    private static Control LegendItem(string color, string label)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        row.Children.Add(new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.Parse(color)) });
        row.Children.Add(new TextBlock { Text = label, Foreground = new SolidColorBrush(Color.Parse("#D5DBE7")) });
        return row;
    }

    private void UpdateLayer()
    {
        if (_result.Layers.Count == 0) return;
        var index = Math.Clamp((int)Math.Round(_layerSlider.Value), 0, _result.Layers.Count - 1);
        var layer = _result.Layers[index];
        _preview.SetLayer(index);
        _layerLabel.Text = $"Layer {layer.Index + 1} / {_result.Layers.Count}    ·    Z = {layer.Height:F2} mm    ·    {layer.Paths.Count} toolpaths";
        _layerLabel.Foreground = Brushes.White;
    }
}
