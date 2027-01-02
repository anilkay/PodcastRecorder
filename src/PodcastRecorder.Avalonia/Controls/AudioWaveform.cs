using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using PodcastRecorder.App.ViewModels;
using PodcastRecorder.Audio.Editing;

namespace PodcastRecorder.App.Controls;

/// <summary>
/// Draws a recording's peak envelope with the found cut regions shaded and a playhead; clicking
/// seeks the preview to that moment.
/// </summary>
public sealed class AudioWaveform : Control
{
    public static readonly StyledProperty<IReadOnlyList<float>?> PeaksProperty =
        AvaloniaProperty.Register<AudioWaveform, IReadOnlyList<float>?>(nameof(Peaks));

    public static readonly StyledProperty<IEnumerable<CutItemViewModel>?> CutsProperty =
        AvaloniaProperty.Register<AudioWaveform, IEnumerable<CutItemViewModel>?>(nameof(Cuts));

    public static readonly StyledProperty<TimeSpan> DurationProperty =
        AvaloniaProperty.Register<AudioWaveform, TimeSpan>(nameof(Duration));

    public static readonly StyledProperty<double> PositionProperty =
        AvaloniaProperty.Register<AudioWaveform, double>(nameof(Position));

    public static readonly StyledProperty<int> RevisionProperty =
        AvaloniaProperty.Register<AudioWaveform, int>(nameof(Revision));

    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<AudioWaveform, IBrush?>(nameof(Stroke));

    public static readonly StyledProperty<IBrush?> CursorBrushProperty =
        AvaloniaProperty.Register<AudioWaveform, IBrush?>(nameof(CursorBrush));

    public static readonly StyledProperty<ICommand?> SeekCommandProperty =
        AvaloniaProperty.Register<AudioWaveform, ICommand?>(nameof(SeekCommand));

    private static readonly IBrush SilenceBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x94, 0xA3, 0xB8)).ToImmutable();
    private static readonly IBrush FillerBrush = new SolidColorBrush(Color.FromArgb(0x88, 0xF5, 0x9E, 0x0B)).ToImmutable();
    private static readonly IBrush RepeatBrush = new SolidColorBrush(Color.FromArgb(0x88, 0x6D, 0x28, 0xD9)).ToImmutable();
    private static readonly IBrush BreathBrush = new SolidColorBrush(Color.FromArgb(0x88, 0x0E, 0x74, 0x90)).ToImmutable();
    private static readonly IBrush DisabledBrush = new SolidColorBrush(Color.FromArgb(0x22, 0x94, 0xA3, 0xB8)).ToImmutable();
    private static readonly IBrush MidlineBrush = new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80)).ToImmutable();

    static AudioWaveform() =>
        AffectsRender<AudioWaveform>(PeaksProperty, CutsProperty, DurationProperty, PositionProperty, RevisionProperty,
            StrokeProperty, CursorBrushProperty);

    private static readonly IPen MidlinePen = new Pen(MidlineBrush, 1).ToImmutable();

    // The peak lines as one geometry, rebuilt only when the peaks or the size change: a playhead
    // move or a ticked cut redraws a single shape instead of a thousand lines.
    private StreamGeometry? _peakGeometry;
    private IReadOnlyList<float>? _geometryPeaks;
    private Size _geometrySize;

    public AudioWaveform() => Cursor = new Cursor(StandardCursorType.Hand);

    public IReadOnlyList<float>? Peaks
    {
        get => GetValue(PeaksProperty);
        set => SetValue(PeaksProperty, value);
    }

    public IEnumerable<CutItemViewModel>? Cuts
    {
        get => GetValue(CutsProperty);
        set => SetValue(CutsProperty, value);
    }

    public TimeSpan Duration
    {
        get => GetValue(DurationProperty);
        set => SetValue(DurationProperty, value);
    }

    /// <summary>The playhead, as a fraction 0..1 of the recording.</summary>
    public double Position
    {
        get => GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    public int Revision
    {
        get => GetValue(RevisionProperty);
        set => SetValue(RevisionProperty, value);
    }

    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public IBrush? CursorBrush
    {
        get => GetValue(CursorBrushProperty);
        set => SetValue(CursorBrushProperty, value);
    }

    public ICommand? SeekCommand
    {
        get => GetValue(SeekCommandProperty);
        set => SetValue(SeekCommandProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        context.DrawRectangle(Brushes.Transparent, null, bounds);

        if (Duration > TimeSpan.Zero && Cuts is not null)
        {
            double seconds = Duration.TotalSeconds;
            foreach (var cut in Cuts)
            {
                var region = cut.Region;
                double x1 = Math.Clamp(region.Start.TotalSeconds / seconds, 0, 1) * bounds.Width;
                double x2 = Math.Clamp(region.End.TotalSeconds / seconds, 0, 1) * bounds.Width;
                if (x2 <= x1) x2 = Math.Min(bounds.Width, x1 + 1);
                context.DrawRectangle(cut.IsEnabled ? CutBrush(region.Kind) : DisabledBrush, null,
                    new Rect(x1, 0, x2 - x1, bounds.Height));
            }
        }

        double mid = bounds.Height / 2;
        context.DrawLine(MidlinePen, new Point(0, mid), new Point(bounds.Width, mid));
        if (Peaks is { Count: > 0 } peaks)
        {
            context.DrawGeometry(null, new Pen(Stroke ?? Brushes.SteelBlue, 1.2), PeakGeometry(peaks, bounds.Size));

            double cursor = Math.Clamp(Position, 0, 1) * bounds.Width;
            context.DrawLine(new Pen(CursorBrush ?? Brushes.Red, 2), new Point(cursor, 0), new Point(cursor, bounds.Height));
        }
    }

    private StreamGeometry PeakGeometry(IReadOnlyList<float> peaks, Size size)
    {
        if (_peakGeometry is not null && ReferenceEquals(_geometryPeaks, peaks) && _geometrySize == size) return _peakGeometry;

        var geometry = new StreamGeometry();
        double mid = size.Height / 2;
        double step = size.Width / peaks.Count;
        using (var context = geometry.Open())
        {
            for (int i = 0; i < peaks.Count; i++)
            {
                double amplitude = Math.Clamp(peaks[i], 0f, 1f);
                double half = Math.Max(0.5, amplitude * (size.Height / 2 - 2));
                double x = (i + 0.5) * step;
                context.BeginFigure(new Point(x, mid - half), isFilled: false);
                context.LineTo(new Point(x, mid + half));
                context.EndFigure(isClosed: false);
            }
        }

        _peakGeometry = geometry;
        _geometryPeaks = peaks;
        _geometrySize = size;
        return geometry;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Duration <= TimeSpan.Zero || Bounds.Width <= 0 || SeekCommand is not { } command) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        double fraction = Math.Clamp(e.GetPosition(this).X / Bounds.Width, 0, 1);
        var position = TimeSpan.FromTicks((long)(Duration.Ticks * fraction));
        if (command.CanExecute(position)) command.Execute(position);
        e.Handled = true;
    }

    private static IBrush CutBrush(CutKind kind) => kind switch
    {
        CutKind.Silence => SilenceBrush,
        CutKind.Filler => FillerBrush,
        CutKind.Repeat => RepeatBrush,
        _ => BreathBrush,
    };
}
