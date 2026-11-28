using System.Collections;
using System.Windows;
using System.Windows.Media;

namespace AuraClean.Views.Controls;

/// <summary>One slice of a <see cref="SegmentBar"/>.</summary>
public interface IBarSegment
{
    double Value { get; }
    Brush Brush { get; }
}

/// <summary>
/// A rounded horizontal bar split into proportional slices (a stacked bar), with a hairline
/// of the track showing between slices. Slices are scaled to <see cref="Total"/>, or to their
/// sum when Total is 0.
/// </summary>
public sealed class SegmentBar : FrameworkElement
{
    private const double Gap = 2;

    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments), typeof(IEnumerable), typeof(SegmentBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TotalProperty = DependencyProperty.Register(
        nameof(Total), typeof(double), typeof(SegmentBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackProperty = DependencyProperty.Register(
        nameof(Track), typeof(Brush), typeof(SegmentBar),
        new FrameworkPropertyMetadata(Brushes.Transparent, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CornerRadiusProperty = DependencyProperty.Register(
        nameof(CornerRadius), typeof(double), typeof(SegmentBar),
        new FrameworkPropertyMetadata(3.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public IEnumerable? Segments
    {
        get => (IEnumerable?)GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    public double Total
    {
        get => (double)GetValue(TotalProperty);
        set => SetValue(TotalProperty, value);
    }

    public Brush Track
    {
        get => (Brush)GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public double CornerRadius
    {
        get => (double)GetValue(CornerRadiusProperty);
        set => SetValue(CornerRadiusProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double width = ActualWidth, height = ActualHeight;
        if (width <= 0 || height <= 0)
            return;

        var bounds = new Rect(0, 0, width, height);
        dc.PushClip(new RectangleGeometry(bounds, CornerRadius, CornerRadius));
        dc.DrawRectangle(Track, null, bounds);

        var segments = Segments?.OfType<IBarSegment>().Where(s => s.Value > 0).ToList() ?? [];
        double total = Total > 0 ? Total : segments.Sum(s => s.Value);
        if (total > 0)
        {
            double x = 0;
            foreach (var segment in segments)
            {
                double w = width * segment.Value / total;
                double drawn = Math.Min(w > Gap * 2 ? w - Gap : w, width - x);
                if (drawn > 0)
                    dc.DrawRectangle(segment.Brush, null, new Rect(x, 0, drawn, height));
                x += w;
                if (x >= width)
                    break;
            }
        }

        dc.Pop();
    }
}
