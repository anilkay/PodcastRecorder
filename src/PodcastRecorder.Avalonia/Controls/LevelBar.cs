using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace PodcastRecorder.App.Controls;

/// <summary>A vertical studio level bar with a green/amber/red gradient and peak-hold bar.</summary>
public sealed class LevelBar : Control
{
    public static readonly StyledProperty<double> ValueProperty = AvaloniaProperty.Register<LevelBar, double>(nameof(Value));

    public static readonly StyledProperty<double> PeakProperty = AvaloniaProperty.Register<LevelBar, double>(nameof(Peak));

    public static readonly StyledProperty<IBrush?> FillProperty = AvaloniaProperty.Register<LevelBar, IBrush?>(nameof(Fill));

    public static readonly StyledProperty<IBrush?> TrackProperty = AvaloniaProperty.Register<LevelBar, IBrush?>(nameof(Track));

    private static readonly IBrush PeakGreenBrush = new SolidColorBrush(Color.FromRgb(0x34, 0xC7, 0x59)).ToImmutable();
    private static readonly IBrush PeakAmberBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0xA5, 0x24)).ToImmutable();
    private static readonly IBrush PeakRedBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44)).ToImmutable();

    private static readonly IBrush MeterGradient = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromRgb(0x34, 0xC7, 0x59), 0.0),
            new GradientStop(Color.FromRgb(0x34, 0xC7, 0x59), 0.72),
            new GradientStop(Color.FromRgb(0xF5, 0xA5, 0x24), 0.85),
            new GradientStop(Color.FromRgb(0xEF, 0x44, 0x44), 0.95),
            new GradientStop(Color.FromRgb(0xEF, 0x44, 0x44), 1.0),
        },
    }.ToImmutable();

    static LevelBar() => AffectsRender<LevelBar>(ValueProperty, PeakProperty, FillProperty, TrackProperty);

    /// <summary>0 to 1.</summary>
    public double Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>Peak-hold position, 0 to 1.</summary>
    public double Peak
    {
        get => GetValue(PeakProperty);
        set => SetValue(PeakProperty, value);
    }

    public IBrush? Fill
    {
        get => GetValue(FillProperty);
        set => SetValue(FillProperty, value);
    }

    public IBrush? Track
    {
        get => GetValue(TrackProperty);
        set => SetValue(TrackProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;

        context.DrawRectangle(Track, null, bounds, 2, 2);
        double height = bounds.Height * Math.Clamp(Value, 0, 1);
        if (height > 0.5)
        {
            using (context.PushClip(new RoundedRect(new Rect(0, bounds.Height - height, bounds.Width, height), 2)))
            {
                context.DrawRectangle(MeterGradient, null, bounds, 2, 2);
            }
        }

        double peak = Math.Clamp(Peak, 0, 1);
        if (peak > 0.02)
        {
            double y = Math.Clamp(bounds.Height * (1 - peak) - 1, 0, Math.Max(0, bounds.Height - 2));
            IBrush peakBrush;
            if (peak >= 0.92) peakBrush = PeakRedBrush;
            else if (peak >= 0.75) peakBrush = PeakAmberBrush;
            else peakBrush = PeakGreenBrush;
            context.DrawRectangle(peakBrush, null, new Rect(0, y, bounds.Width, Math.Min(2, bounds.Height)), 1, 1);
        }
    }
}
