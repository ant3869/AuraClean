using System.Windows;
using System.Windows.Media;

namespace AuraClean.Views.Controls;

/// <summary>
/// A small line-and-area chart of recent samples (0..Maximum), newest at the right edge.
/// The line fills from the right as samples arrive, so the time scale stays fixed at
/// <see cref="Capacity"/> samples. NaN samples are drawn as zero. Decorative: the value
/// shown next to it carries the reading for screen readers.
/// </summary>
public sealed class Sparkline : FrameworkElement
{
    private const double FillOpacity = 0.16;
    private const double LineThickness = 1.5;

    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IReadOnlyList<double>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(Sparkline),
        new FrameworkPropertyMetadata(Brushes.Gray, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CapacityProperty = DependencyProperty.Register(
        nameof(Capacity), typeof(int), typeof(Sparkline),
        new FrameworkPropertyMetadata(60, FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<double>? Values
    {
        get => (IReadOnlyList<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public Brush Stroke
    {
        get => (Brush)GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public int Capacity
    {
        get => (int)GetValue(CapacityProperty);
        set => SetValue(CapacityProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var values = Values;
        double width = ActualWidth, height = ActualHeight;
        if (values is null || values.Count < 2 || width <= 0 || height <= 0 || Maximum <= 0)
            return;

        int capacity = Math.Max(Capacity, values.Count);
        double step = width / (capacity - 1);
        double startX = width - (values.Count - 1) * step;
        Point PointAt(int i)
        {
            double v = double.IsNaN(values[i]) ? 0 : Math.Clamp(values[i] / Maximum, 0, 1);
            return new Point(startX + i * step, height - LineThickness - v * (height - 2 * LineThickness));
        }

        var line = new StreamGeometry();
        var area = new StreamGeometry();
        using (var l = line.Open())
        using (var a = area.Open())
        {
            var first = PointAt(0);
            l.BeginFigure(first, isFilled: false, isClosed: false);
            a.BeginFigure(new Point(first.X, height), isFilled: true, isClosed: true);
            a.LineTo(first, isStroked: false, isSmoothJoin: false);
            for (int i = 1; i < values.Count; i++)
            {
                var p = PointAt(i);
                l.LineTo(p, isStroked: true, isSmoothJoin: true);
                a.LineTo(p, isStroked: false, isSmoothJoin: false);
            }
            a.LineTo(new Point(width, height), isStroked: false, isSmoothJoin: false);
        }
        line.Freeze();
        area.Freeze();

        if (Stroke is SolidColorBrush solid)
        {
            var fill = new SolidColorBrush(solid.Color) { Opacity = FillOpacity };
            fill.Freeze();
            dc.DrawGeometry(fill, null, area);
        }

        var pen = new Pen(Stroke, LineThickness) { LineJoin = PenLineJoin.Round };
        pen.Freeze();
        dc.DrawGeometry(null, pen, line);
    }
}
