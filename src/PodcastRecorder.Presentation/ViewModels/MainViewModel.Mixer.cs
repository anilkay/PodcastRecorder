using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PodcastRecorder.App.Localization;
using PodcastRecorder.Audio;
using PodcastRecorder.Audio.Masking;
using PodcastRecorder.Audio.Mixing;

namespace PodcastRecorder.App.ViewModels;

public partial class MainViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MasterVolumeText))]
    public partial double MasterVolume { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MonitorVolumeText))]
    public partial double MonitorVolume { get; set; }

    public string MasterVolumeText => ChannelStripViewModel.FormatGain(MasterVolume);

    public string MonitorVolumeText => ChannelStripViewModel.FormatGain(MonitorVolume);

    [RelayCommand]
    private void ResetMasterVolume() => MasterVolume = 1.0;

    [RelayCommand]
    private void ResetMonitorVolume() => MonitorVolume = 1.0;

    /// <summary>The on-air switch: off silences the microphone, on opens it and ducks the music.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MicrophoneButtonText))]
    public partial bool IsMicrophoneLive { get; set; } = true;

    public string MicrophoneButtonText => IsMicrophoneLive ? Loc.T("Main_MicOn") : Loc.T("Main_MicOff");

    [ObservableProperty]
    public partial bool DuckingEnabled { get; set; }

    /// <summary>Music level under the live microphone, in dB.</summary>
    [ObservableProperty]
    public partial double DuckLevelDb { get; set; }

    public IReadOnlyList<DuckingModeOption> DuckingModes { get; } =
    [
        new(DuckingMode.WhileMicrophoneLive, "Ducking_WhileMicLive"),
        new(DuckingMode.WhileSpeaking, "Ducking_WhileSpeaking"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsVoiceDucking))]
    public partial DuckingModeOption? SelectedDuckingMode { get; set; }

    public bool IsVoiceDucking => SelectedDuckingMode?.Mode == DuckingMode.WhileSpeaking;

    /// <summary>Microphone level above which speech is detected, in dBFS.</summary>
    [ObservableProperty]
    public partial double VoiceThresholdDb { get; set; }

    [ObservableProperty]
    public partial bool IsVoiceDetected { get; set; }

    [ObservableProperty]
    public partial bool LimiterEnabled { get; set; }

    /// <summary>RNNoise on every microphone: removes hum, fans and keyboard noise live.</summary>
    [ObservableProperty]
    public partial bool NoiseReductionEnabled { get; set; }

    public bool IsNoiseReductionAvailable => AudioEngine.IsNoiseReductionAvailable;

    public string NoiseReductionTip => Loc.T(IsNoiseReductionAvailable ? "Main_NoiseReductionTip" : "Main_NoiseReductionUnavailable");

    public IReadOnlyList<MaskOption> MaskOptions => MaskOption.All;

    /// <summary>The style Ctrl+K puts on; the last one picked.</summary>
    private VoiceMaskStyle _lastMaskStyle = VoiceMaskStyle.Deep;

    /// <summary>
    /// The "Ses maskesi" picker on the record bar: picking sets every microphone. It shows the
    /// microphones' mask when they all have the same one, and nothing when they differ (one is
    /// masked on its own strip, e.g. a guest's).
    /// </summary>
    public MaskOption? Mask
    {
        get
        {
            var masks = _microphoneStrips.Select(m => m.Mask).Distinct().ToList();
            return masks.Count switch
            {
                0 => MaskOption.None,
                1 => masks[0],
                _ => null,
            };
        }
        set
        {
            if (value is null || ReferenceEquals(value, Mask)) return;
            if (_microphoneStrips.Count == 0 && value.Style is not null)
            {
                StatusMessage = Loc.T("Mask_NoMicrophone");
            }

            foreach (var strip in _microphoneStrips) strip.Mask = value;
            NotifyMaskChanged();
        }
    }

    /// <summary>At least one microphone is masked.</summary>
    public bool IsVoiceMasked => _microphoneStrips.Any(m => m.IsMasked);

    /// <summary>The microphones have different masks; the record bar says so instead of showing one.</summary>
    public bool IsMaskMixed => Mask is null;

    [ObservableProperty]
    public partial bool IsLimiting { get; set; }

    partial void OnMasterVolumeChanged(double value) => _engine.Mixer.MasterVolume = (float)value;

    partial void OnMonitorVolumeChanged(double value) => _engine.Mixer.MonitorVolume = (float)value;

    partial void OnIsMicrophoneLiveChanged(bool value) => _engine.IsMicrophoneLive = value;

    partial void OnDuckingEnabledChanged(bool value) => _engine.DuckingEnabled = value;

    partial void OnDuckLevelDbChanged(double value) => _engine.DuckLevelDb = value;

    partial void OnSelectedDuckingModeChanged(DuckingModeOption? value)
    {
        if (value is not null) _engine.DuckingMode = value.Mode;
    }

    partial void OnVoiceThresholdDbChanged(double value) => _engine.VoiceThresholdDb = value;

    partial void OnLimiterEnabledChanged(bool value) => _engine.Mixer.Limiter.Enabled = value;

    partial void OnNoiseReductionEnabledChanged(bool value) => _engine.NoiseReductionEnabled = value;

    private void OnMicrophoneMaskChanged(ChannelStripViewModel strip)
    {
        _engine.SetMask(strip.Channel, strip.Mask.Style);
        if (strip.Mask.Style is { } style) _lastMaskStyle = style;
        NotifyMaskChanged();
    }

    private void NotifyMaskChanged()
    {
        OnPropertyChanged(nameof(Mask));
        OnPropertyChanged(nameof(IsVoiceMasked));
        OnPropertyChanged(nameof(IsMaskMixed));
    }

    /// <summary>Ctrl+K: takes every mask off, or puts the last style picked on every microphone.</summary>
    [RelayCommand]
    private void ToggleVoiceMask()
    {
        Mask = IsVoiceMasked ? MaskOption.None : MaskOption.For(_lastMaskStyle);
        if (_microphoneStrips.Count > 0) StatusMessage = Loc.F("Mask_Status", Mask?.Name ?? "");
    }

    [RelayCommand]
    private void ToggleMicrophone() => IsMicrophoneLive = !IsMicrophoneLive;
}
