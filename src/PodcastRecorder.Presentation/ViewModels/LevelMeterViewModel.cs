using CommunityToolkit.Mvvm.ComponentModel;
using PodcastRecorder.Audio.Mixing;

namespace PodcastRecorder.App.ViewModels;

/// <summary>
/// Turns raw peaks into meter positions on a -60..0 dB scale, with a falling needle and a
/// clip light that stays on for a moment so it can be noticed.
/// </summary>
public partial class LevelMeterViewModel(PeakMeter meter) : ObservableObject
{
    private const double FloorDb = -60;
    private const double FallPerTick = 0.04;
    private const int PeakHoldTicks = 16;
    private const double PeakFallPerTick = 0.025;
    private const int ClipHoldTicks = 30;

    private int _leftPeakHold;
    private int _rightPeakHold;
    private int _clipTicks;

    [ObservableProperty]
    public partial double Left { get; set; }

    [ObservableProperty]
    public partial double Right { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PeakText))]
    public partial double LeftPeak { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PeakText))]
    public partial double RightPeak { get; set; }

    /// <summary>Higher of the two held peaks, on the same scale as the bars.</summary>
    public string PeakText
    {
        get
        {
            double peak = Math.Max(LeftPeak, RightPeak);
            return peak > 0 ? $"{(1 - peak) * FloorDb:0.0} dBFS" : "– dBFS";
        }
    }

    [ObservableProperty]
    public partial bool IsClipping { get; set; }

    public void Refresh()
    {
        var level = meter.ReadAndReset();
        double left = ToMeter(level.Left);
        double right = ToMeter(level.Right);
        Left = Fall(Left, left);
        Right = Fall(Right, right);
        LeftPeak = HoldPeak(LeftPeak, left, ref _leftPeakHold);
        RightPeak = HoldPeak(RightPeak, right, ref _rightPeakHold);

        if (level.IsClipping) _clipTicks = ClipHoldTicks;
        else if (_clipTicks > 0) _clipTicks--;
        IsClipping = _clipTicks > 0;
    }

    private static double HoldPeak(double current, double next, ref int holdTicks)
    {
        if (next >= current)
        {
            holdTicks = PeakHoldTicks;
            return next;
        }

        if (holdTicks > 0)
        {
            holdTicks--;
            return current;
        }

        return Math.Max(next, current - PeakFallPerTick);
    }

    private static double Fall(double previous, double next) => Math.Max(next, previous - FallPerTick);

    private static double ToMeter(float peak)
    {
        if (peak <= 0) return 0;
        double db = 20 * Math.Log10(peak);
        return Math.Clamp((db - FloorDb) / -FloorDb, 0, 1);
    }
}
