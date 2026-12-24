using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using PodcastRecorder.App.ViewModels;
using PodcastRecorder.Audio.Editing;

namespace PodcastRecorder.App.Controls;

/// <summary>
/// Draws a recording's peak envelope with the found cut regions shaded and a playhead; clicking
/// seeks the preview to that moment.
/// </summary>
public sealed class AudioWaveform : FrameworkElement
{
    public static readonly DependencyProperty PeaksProperty = DependencyProperty.Register(
        nameof(Peaks), typeof(IReadOnlyList<float>), typeof(AudioWaveform),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CutsProperty = DependencyProperty.Register(
        nameof(Cuts), typeof(IEnumerable<CutItemViewModel>), typeof(AudioWaveform),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DurationProperty = DependencyProperty.Register(
        nameof(Duration), typeof(TimeSpan), typeof(AudioWaveform),
        new FrameworkPropertyMetadata(TimeSpan.Zero, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty PositionProperty = DependencyProperty.Register(
        nameof(Position), typeof(double), typeof(AudioWaveform),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RevisionProperty = DependencyProperty.Register(
        nameof(Revision), typeof(int), typeof(AudioWaveform),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(
        nameof(Stroke), typeof(Brush), typeof(AudioWaveform),
        new FrameworkPropertyMetadata(Brushes.SteelBlue, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CursorBrushProperty = DependencyProperty.Register(
        nameof(CursorBrush), typeof(Brush), typeof(AudioWaveform),
        new FrameworkPropertyMetadata(Brushes.Red, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty SeekCommandProperty = DependencyProperty.Register(
        nameof(SeekCommand), typeof(ICommand), typeof(AudioWaveform), new PropertyMetadata(null));

    private static readonly Brush SilenceBrush = Frozen(Color.FromArgb(0x66, 0x94, 0xA3, 0xB8));
    private static readonly Brush FillerBrush = Frozen(Color.FromArgb(0x88, 0xF5, 0x9E, 0x0B));
    private static readonly Brush RepeatBrush = Frozen(Color.FromArgb(0x88, 0x6D, 0x28, 0xD9));
    private static readonly Brush BreathBrush = Frozen(Color.FromArgb(0x88, 0x0E, 0x74, 0x90));
    private static readonly Brush DisabledBrush = Frozen(Color.FromArgb(0x22, 0x94, 0xA3, 0xB8));
    private static readonly Brush MidlineBrush = Frozen(Color.FromArgb(0x33, 0x80, 0x80, 0x80));

    private static readonly Pen MidlinePen = FrozenPen(MidlineBrush, 1);

    // The peak lines as one frozen geometry, rebuilt only when the peaks or the size change: a
    // playhead move or a ticked cut redraws a single shape instead of a thousand lines.
    private StreamGeometry? _peakGeometry;
    private IReadOnlyList<float>? _geometryPeaks;
    private Size _geometrySize;

    public AudioWaveform() => Cursor = Cursors.Hand;

    public IReadOnlyList<float>? Peaks
    {
        get => GetValue(PeaksProperty) as IReadOnlyList<float>;
        set => SetValue(PeaksProperty, value);
    }

    public IEnumerable<CutItemViewModel>? Cuts
    {
        get => GetValue(CutsProperty) as IEnumerable<CutItemViewModel>;
        set => SetValue(CutsProperty, value);
    }

    public TimeSpan Duration
    {
        get => (TimeSpan)GetValue(DurationProperty);
        set => SetValue(DurationProperty, value);
    }

    /// <summary>The playhead, as a fraction 0..1 of the recording.</summary>
    public double Position
    {
        get => (double)GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    public int Revision
    {
        get => (int)GetValue(RevisionProperty);
        set => SetValue(RevisionProperty, value);
    }

    public Brush? Stroke
    {
        get => GetValue(StrokeProperty) as Brush;
        set => SetValue(StrokeProperty, value);
    }

    public Brush? CursorBrush
    {
        get => GetValue(CursorBrushProperty) as Brush;
        set => SetValue(CursorBrushProperty, value);
    }

    public ICommand? SeekCommand
    {
        get => GetValue(SeekCommandProperty) as ICommand;
        set => SetValue(SeekCommandProperty, value);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w <= 0 || h <= 0) return;

        // Transparent background gives the whole area hit-testing for clicks.
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        if (Duration > TimeSpan.Zero && Cuts is not null)
        {
            double seconds = Duration.TotalSeconds;
            foreach (var cut in Cuts)
            {
                var region = cut.Region;
                double x1 = Math.Clamp(region.Start.TotalSeconds / seconds, 0, 1) * w;
                double x2 = Math.Clamp(region.End.TotalSeconds / seconds, 0, 1) * w;
                if (x2 <= x1) x2 = Math.Min(w, x1 + 1);
                dc.DrawRectangle(cut.IsEnabled ? CutBrush(region.Kind) : DisabledBrush, null, new Rect(x1, 0, x2 - x1, h));
            }
        }

        double mid = h / 2;
        dc.DrawLine(MidlinePen, new Point(0, mid), new Point(w, mid));
        if (Peaks is { Count: > 0 } peaks)
        {
            dc.DrawGeometry(null, new Pen(Stroke ?? Brushes.SteelBlue, 1.2), PeakGeometry(peaks, w, h));

            double cursor = Math.Clamp(Position, 0, 1) * w;
            dc.DrawLine(new Pen(CursorBrush ?? Brushes.Red, 2), new Point(cursor, 0), new Point(cursor, h));
        }
    }

    private StreamGeometry PeakGeometry(IReadOnlyList<float> peaks, double w, double h)
    {
        var size = new Size(w, h);
        if (_peakGeometry is not null && ReferenceEquals(_geometryPeaks, peaks) && _geometrySize == size) return _peakGeometry;

        var geometry = new StreamGeometry();
        double mid = h / 2;
        double step = w / peaks.Count;
        using (var context = geometry.Open())
        {
            for (int i = 0; i < peaks.Count; i++)
            {
                double amplitude = Math.Clamp(peaks[i], 0f, 1f);
                double half = Math.Max(0.5, amplitude * (h / 2 - 2));
                double x = (i + 0.5) * step;
                context.BeginFigure(new Point(x, mid - half), isFilled: false, isClosed: false);
                context.LineTo(new Point(x, mid + half), isStroked: true, isSmoothJoin: false);
            }
        }

        geometry.Freeze();
        _peakGeometry = geometry;
        _geometryPeaks = peaks;
        _geometrySize = size;
        return geometry;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Duration <= TimeSpan.Zero || ActualWidth <= 0 || SeekCommand is not { } command) return;
        double fraction = Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1);
        var position = TimeSpan.FromTicks((long)(Duration.Ticks * fraction));
        if (command.CanExecute(position)) command.Execute(position);
        e.Handled = true;
    }

    private static Brush CutBrush(CutKind kind) => kind switch
    {
        CutKind.Silence => SilenceBrush,
        CutKind.Filler => FillerBrush,
        CutKind.Repeat => RepeatBrush,
        _ => BreathBrush,
    };

    private static Pen FrozenPen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }

    private static Brush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }
}
