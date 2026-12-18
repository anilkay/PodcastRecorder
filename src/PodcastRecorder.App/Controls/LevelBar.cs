using System.Windows;
using System.Windows.Media;

namespace PodcastRecorder.App.Controls;

/// <summary>
/// A vertical studio level meter with a green/amber/red gradient and a 2 px peak-hold bar.
/// </summary>
public sealed class LevelBar : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(LevelBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PeakProperty = DependencyProperty.Register(
        nameof(Peak), typeof(double), typeof(LevelBar),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty TrackBrushProperty = DependencyProperty.Register(
        nameof(TrackBrush), typeof(Brush), typeof(LevelBar),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    private static readonly Brush DefaultTrackBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x30, 0x34, 0x3D)));
    private static readonly Brush PeakGreenBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x34, 0xC7, 0x59)));
    private static readonly Brush PeakAmberBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xF5, 0xA5, 0x24)));
    private static readonly Brush PeakRedBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44)));

    private static readonly Brush MeterGradient = Freeze(new LinearGradientBrush(
        new GradientStopCollection
        {
            new(Color.FromRgb(0x34, 0xC7, 0x59), 0.0),
            new(Color.FromRgb(0x34, 0xC7, 0x59), 0.72),
            new(Color.FromRgb(0xF5, 0xA5, 0x24), 0.85),
            new(Color.FromRgb(0xEF, 0x44, 0x44), 0.95),
            new(Color.FromRgb(0xEF, 0x44, 0x44), 1.0),
        },
        new Point(0, 1),
        new Point(0, 0)));

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Peak
    {
        get => (double)GetValue(PeakProperty);
        set => SetValue(PeakProperty, value);
    }

    public Brush? TrackBrush
    {
        get => (Brush?)GetValue(TrackBrushProperty);
        set => SetValue(TrackBrushProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        var full = new Rect(0, 0, w, h);
        dc.DrawRoundedRectangle(TrackBrush ?? DefaultTrackBrush, null, full, 2, 2);

        double fillHeight = h * Math.Clamp(Value, 0, 1);
        if (fillHeight > 0.5)
        {
            dc.PushClip(new RectangleGeometry(new Rect(0, h - fillHeight, w, fillHeight), 2, 2));
            dc.DrawRoundedRectangle(MeterGradient, null, full, 2, 2);
            dc.Pop();
        }

        double peak = Math.Clamp(Peak, 0, 1);
        if (peak > 0.02)
        {
            double y = Math.Clamp(h * (1 - peak) - 1, 0, Math.Max(0, h - 2));
            Brush peakBrush;
            if (peak >= 0.92) peakBrush = PeakRedBrush;
            else if (peak >= 0.75) peakBrush = PeakAmberBrush;
            else peakBrush = PeakGreenBrush;
            dc.DrawRoundedRectangle(peakBrush, null, new Rect(0, y, w, Math.Min(2, h)), 1, 1);
        }
    }

    private static T Freeze<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}
