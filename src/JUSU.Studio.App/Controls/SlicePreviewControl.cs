using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using JUSU.Studio.Slicer.Slicing;
using System.Numerics;

namespace JUSU.Studio.App.Controls;

/// <summary>Draws the real perimeter and infill toolpaths for the selected slice layer.</summary>
public sealed class SlicePreviewControl : Control
{
    private SliceResult? _result;
    private int _layerIndex;

    public void SetSlice(SliceResult result, int layerIndex)
    {
        _result = result ?? throw new ArgumentNullException(nameof(result));
        SetLayer(layerIndex);
    }

    public void SetLayer(int layerIndex)
    {
        _layerIndex = _result is null ? 0 : Math.Clamp(layerIndex, 0, _result.Layers.Count - 1);
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var bounds = Bounds;
        context.FillRectangle(new SolidColorBrush(Color.Parse("#171923")), bounds);
        if (_result is null || _result.Layers.Count == 0 || bounds.Width <= 1 || bounds.Height <= 1) return;

        var bedWidth = Math.Max(1f, _result.BedWidth);
        var bedDepth = Math.Max(1f, _result.BedDepth);
        var padding = 28d;
        var scale = Math.Min((bounds.Width - padding * 2) / bedWidth, (bounds.Height - padding * 2) / bedDepth);
        if (!double.IsFinite(scale) || scale <= 0) return;
        var drawWidth = bedWidth * scale;
        var drawHeight = bedDepth * scale;
        var left = (bounds.Width - drawWidth) / 2;
        var top = (bounds.Height - drawHeight) / 2;
        var bedPen = new Pen(new SolidColorBrush(Color.Parse("#667085")), 1.5);
        context.DrawRectangle(null, bedPen, new Rect(left, top, drawWidth, drawHeight));

        var layer = _result.Layers[Math.Clamp(_layerIndex, 0, _result.Layers.Count - 1)];
        var perimeterPen = new Pen(new SolidColorBrush(Color.Parse("#F2A65A")), 2.0);
        var infillPen = new Pen(new SolidColorBrush(Color.Parse("#62C7B5")), 1.25);
        var skinPen = new Pen(new SolidColorBrush(Color.Parse("#A78BFA")), 1.5);
        foreach (var path in layer.Paths)
        {
            if (path.Points.Count < 2) continue;
            var pen = path.IsSolidSkin ? skinPen : path.IsInfill ? infillPen : perimeterPen;
            for (var i = 0; i < path.Points.Count - 1; i++)
                context.DrawLine(pen, Map(path.Points[i]), Map(path.Points[i + 1]));
            if (path.Closed)
                context.DrawLine(pen, Map(path.Points[^1]), Map(path.Points[0]));
        }

        Point Map(Vector2 point) => new(
            left + (point.X + _result.BedOffsetX) * scale,
            top + (point.Y + _result.BedOffsetY) * scale);
    }
}
