using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PodcastRecorder.Audio.Mixing;

namespace PodcastRecorder.App.ViewModels;

public partial class ChannelStripViewModel : ObservableObject
{
    private readonly Action<ChannelStripViewModel>? _remove;

    /// <param name="remove">Set for channels the user can remove, i.e. microphones.</param>
    public ChannelStripViewModel(MixerChannel channel, string? deviceName = null, Action<ChannelStripViewModel>? remove = null)
    {
        Channel = channel;
        DeviceName = deviceName;
        _remove = remove;
        Volume = channel.Volume;
        MonitorEnabled = channel.MonitorEnabled;
        Meter = new LevelMeterViewModel(channel.Meter);
    }

    public MixerChannel Channel { get; }

    /// <summary>The strip's title in the current language (the channel's own name if <see cref="NameSource"/> is not set).</summary>
    public string Name => NameSource?.Invoke() ?? Channel.Name;

    /// <summary>Gives the title in the current language, so it follows a language switch.</summary>
    public Func<string>? NameSource { get; init; }

    public Func<string>? ShortcutSource { get; init; }

    public string? ShortcutHint => ShortcutSource?.Invoke();

    /// <summary>The number of a microphone strip ("Mikrofon 2"); 0 for other channels.</summary>
    public int MicrophoneNumber { get; init; }
    /// <summary>The input device behind a microphone strip.</summary>
    public string? DeviceName { get; }

    public string? DeviceId { get; init; }

    public bool CanRemove => _remove is not null;

    public LevelMeterViewModel Meter { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(VolumeText))]
    public partial double Volume { get; set; }

    public string VolumeText => FormatGain(Volume);

    internal static string FormatGain(double volume)
    {
        if (volume <= 0.001) return "-∞ dB";
        if (Math.Abs(volume - 1.0) < 0.015) return "0 dB";
        return string.Create(CultureInfo.InvariantCulture, $"{20 * Math.Log10(volume):+0.0;-0.0} dB");
    }

    [RelayCommand]
    private void ResetVolume() => Volume = 1.0;

    [ObservableProperty]
    public partial bool IsMuted { get; set; }

    [ObservableProperty]
    public partial bool MonitorEnabled { get; set; }

    /// <summary>How the voice on this microphone is disguised, or Yok (only microphone strips can be masked).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMasked))]
    public partial MaskOption Mask { get; set; } = MaskOption.None;

    public bool IsMasked => Mask.Style is not null;

    public IReadOnlyList<MaskOption> MaskOptions => MaskOption.All;

    /// <summary>Called when <see cref="Mask"/> changes; set for microphone strips.</summary>
    public Action<ChannelStripViewModel>? MaskChanged { get; init; }

    public bool CanMask => MaskChanged is not null;

    partial void OnVolumeChanged(double value) => Channel.Volume = (float)value;

    partial void OnIsMutedChanged(bool value) => Channel.IsMuted = value;

    partial void OnMonitorEnabledChanged(bool value) => Channel.MonitorEnabled = value;

    partial void OnMaskChanged(MaskOption oldValue, MaskOption newValue)
    {
        // A combo box clears its selection while its items are replaced (a language switch).
        if ((object?)newValue is null)
        {
            Mask = oldValue ?? MaskOption.None;
            return;
        }

        MaskChanged?.Invoke(this);
    }

    [RelayCommand]
    private void Remove() => _remove?.Invoke(this);
}
