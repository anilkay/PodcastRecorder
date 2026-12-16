using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PodcastRecorder.App.Services;
using PodcastRecorder.Audio;
using PodcastRecorder.Audio.Devices;
using PodcastRecorder.Audio.Masking;
using PodcastRecorder.Audio.Mixing;
using PodcastRecorder.Audio.Recording;
using PodcastRecorder.Audio.Sources;
using PodcastRecorder.App.Localization;

namespace PodcastRecorder.App.ViewModels;

/// <summary>A ducking mode; <see cref="Name"/> is in the current language.</summary>
public sealed record DuckingModeOption(DuckingMode Mode, string NameKey)
{
    public string Name => Loc.T(NameKey);
}

/// <summary>The lossless capture of a recording and the file it becomes once normalized.</summary>
internal sealed record PendingNormalization(string CapturePath, RecordingTarget Final);

public partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly AudioEngine _engine = new();
    private readonly IAudioBackend _devices;
    private readonly SettingsStore _settingsStore;
    private readonly AppSettings _settings;
    private readonly IFileDialogs _dialogs;
    private readonly IThemeService _theme;
    private readonly SynchronizationContext _ui;
    private readonly PeriodicTimer _timer = new(TimeSpan.FromMilliseconds(50));
    private readonly List<ChannelStripViewModel> _microphoneStrips = [];
    private bool _initialized;
    private bool _disposed;
    private int _refreshTicks;
    private PendingNormalization? _pendingNormalization;

    /// <param name="audio">The sound system; WASAPI when not given (the Windows app).</param>
    public MainViewModel(SettingsStore settingsStore, IFileDialogs dialogs, ILiveSettingsDialog liveDialog, IThemeService theme, IAudioBackend? audio = null)
    {
        _devices = audio ?? new WasapiBackend();
        _settingsStore = settingsStore;
        _settings = settingsStore.Load();
        _dialogs = dialogs;
        _theme = theme;
        _ui = SynchronizationContext.Current ?? new SynchronizationContext();

        Playlist = new PlaylistViewModel(_engine.Playlist, dialogs, _ui) { AutoAdvance = _settings.AutoAdvance };
        Jingles = new JinglePadViewModel(_engine.Jingles, dialogs, _ui);
        Browser = new FolderBrowserViewModel(dialogs, path => Playlist.AddFiles([path]));
        MasterMeter = new LevelMeterViewModel(_engine.Mixer.MasterMeter);
        Live = new LiveStreamViewModel(_engine.Live, _settings.Live, liveDialog, () => _engine.IsOutputRunning, _ui);
        Ai = new AiViewModel(_settings.Ai, () => RecordingFolder, Playlist, Jingles, dialogs);
        Edit = new EditViewModel(_settings.Edit, () => RecordingFolder, () => Ai.WhisperModel, () => Ai.Language,
            _engine.Preview, () => _engine.IsOutputRunning, dialogs, _ui);
        Tags = new RecordingTagsViewModel(_settings.Tags, dialogs, () => LastRecordingPath, message => StatusMessage = message);
        SelectedTheme = ThemeOptions.All.FirstOrDefault(o => o.Theme == _settings.Theme) ?? ThemeOptions.All[0];
        _selectedLanguage = Loc.Languages.FirstOrDefault(l => l.Code == _settings.Language) ?? Loc.Languages[0];
        Playlist.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PlaylistViewModel.CurrentItem)) Live.SetNowPlaying(Playlist.CurrentItem?.Title);
        };

        _engine.Recorder.Faulted += (_, ex) => _ui.Post(_ => StatusMessage = Loc.F("Main_RecordingError", ex.Message), null);
        _engine.Recorder.BackupFaulted += (_, ex) => _ui.Post(_ => StatusMessage = Loc.F("Main_BackupError", ex.Message), null);
        _engine.OutputStopped += (_, ex) =>
        {
            if (ex is not null) _ui.Post(_ => StatusMessage = Loc.F("Main_OutputStopped", ex.Message), null);
        };
    }

    public PlaylistViewModel Playlist { get; }

    public LiveStreamViewModel Live { get; }

    public AiViewModel Ai { get; }

    /// <summary>"Düzenle": cutting silences and filler sounds out of a recording.</summary>
    public EditViewModel Edit { get; }

    /// <summary>"Dosya bilgileri" written into each finished recording.</summary>
    public RecordingTagsViewModel Tags { get; }

    /// <summary>The open tab under the record bar: 0 is "Kayıt", 1 is "Düzenle".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMixerVisible))]
    public partial int SelectedTab { get; set; }

    /// <summary>The mixer row makes room for the list of cuts while editing.</summary>
    public bool IsMixerVisible => SelectedTab == 0;

    public static IReadOnlyList<ThemeOption> Themes => ThemeOptions.All;

    [ObservableProperty]
    public partial ThemeOption SelectedTheme { get; set; }

    partial void OnSelectedThemeChanged(ThemeOption value) => _theme.Apply(value.Theme);

    public static IReadOnlyList<LanguageOption> Languages => Loc.Languages;

    private LanguageOption _selectedLanguage;

    /// <summary>The interface language; changing it switches the texts at once (the window is rebuilt).</summary>
    public LanguageOption SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (value is null || value == _selectedLanguage) return;
            _selectedLanguage = value;
            _settings.Language = value.Code;
            Loc.Apply(value.Code);
            OnPropertyChanged();
            LanguageChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised after <see cref="SelectedLanguage"/> changes; the app then rebuilds its window.</summary>
    public event EventHandler? LanguageChanged;

    public JinglePadViewModel Jingles { get; }

    public FolderBrowserViewModel Browser { get; }

    public ObservableCollection<ChannelStripViewModel> Channels { get; } = [];

    public LevelMeterViewModel MasterMeter { get; }

    public IReadOnlyList<AudioDevice> InputDevices { get; private set; } = [];

    public IReadOnlyList<AudioDevice> OutputDevices { get; private set; } = [];

    public IReadOnlyList<EncoderOption> Encoders => EncoderCatalog.All;

    /// <summary>The device picked in the "add microphone" box.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddMicrophoneCommand))]
    public partial AudioDevice? InputToAdd { get; set; }

    /// <summary>When recording stops, bring the mix to -16 LUFS before writing the final file.</summary>
    [ObservableProperty]
    public partial bool NormalizeOnStop { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(StartRecordingCommand), nameof(TogglePauseCommand), nameof(StopRecordingCommand), nameof(AddMicrophoneCommand), nameof(ToggleCheckCommand))]
    public partial bool IsNormalizing { get; set; }

    /// <summary>Also write every mixer channel to its own file (multitrack).</summary>
    [ObservableProperty]
    public partial bool RecordStems { get; set; }

    /// <summary>Also write a small MP3 safety copy of the mix, in case the app or the computer stops mid-take.</summary>
    [ObservableProperty]
    public partial bool BackupRecording { get; set; } = true;

    [ObservableProperty]
    public partial AudioDevice? SelectedOutput { get; set; }

    [ObservableProperty]
    public partial EncoderOption SelectedEncoder { get; set; } = EncoderCatalog.Default;

    [ObservableProperty]
    public partial string RecordingFolder { get; set; } = "";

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

    [ObservableProperty]
    public partial string MomentaryLoudnessText { get; set; } = "–";

    [ObservableProperty]
    public partial string IntegratedLoudnessText { get; set; } = "–";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(IsRecording), nameof(IsPaused), nameof(StateText), nameof(PauseButtonText))]
    [NotifyCanExecuteChangedFor(nameof(StartRecordingCommand), nameof(TogglePauseCommand), nameof(StopRecordingCommand), nameof(AddMicrophoneCommand), nameof(AddChapterMarkerCommand), nameof(ToggleCheckCommand))]
    public partial RecorderState RecordingState { get; set; }

    [ObservableProperty]
    public partial string ElapsedText { get; set; } = "00:00:00";

    /// <summary>Chapter markers dropped in the current recording.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChapterButtonText))]
    public partial int MarkerCount { get; set; }

    public string ChapterButtonText => MarkerCount == 0 ? Loc.T("Main_ChapterMarker") : Loc.F("Main_ChapterMarkerCount", MarkerCount);

    [ObservableProperty]
    public partial string? StatusMessage { get; set; }

    [ObservableProperty]
    public partial string? LastRecordingPath { get; set; }

    partial void OnLastRecordingPathChanged(string? value) => Edit.UseRecording(value);

    public bool IsIdle => RecordingState == RecorderState.Idle && !IsNormalizing;

    public bool IsRecording => RecordingState == RecorderState.Recording;

    public bool IsPaused => RecordingState == RecorderState.Paused;

    public string StateText => RecordingState switch
    {
        RecorderState.Recording => Loc.T("Main_StateRecording"),
        RecorderState.Paused => Loc.T("Main_StatePaused"),
        _ => Loc.T("Main_StateReady"),
    };

    public string PauseButtonText => IsPaused ? Loc.T("Main_Resume") : Loc.T("Main_Pause");

    public string MicrophoneButtonText => IsMicrophoneLive ? Loc.T("Main_MicOn") : Loc.T("Main_MicOff");

    /// <summary>Opens the devices from the saved settings and starts the audio output.</summary>
    public void Initialize()
    {
        InputDevices = _devices.Inputs;
        OutputDevices = _devices.Outputs;
        OnPropertyChanged(nameof(InputDevices));
        OnPropertyChanged(nameof(OutputDevices));

        Channels.Add(new ChannelStripViewModel(_engine.MusicChannel) { Volume = _settings.MusicVolume, NameSource = () => Loc.T("Channel_Music") });
        Channels.Add(new ChannelStripViewModel(_engine.JingleChannel) { Volume = _settings.JingleVolume, NameSource = () => Loc.T("Channel_Jingle") });
        MasterVolume = _settings.MasterVolume;
        MonitorVolume = _settings.MonitorVolume;
        DuckingEnabled = _settings.DuckingEnabled;
        DuckLevelDb = _settings.DuckLevelDb;
        _engine.DuckingEnabled = DuckingEnabled;
        _engine.DuckLevelDb = DuckLevelDb;
        SelectedDuckingMode = DuckingModes.FirstOrDefault(m => m.Mode == _settings.DuckingMode) ?? DuckingModes[0];
        VoiceThresholdDb = _settings.VoiceThresholdDb;
        _engine.VoiceThresholdDb = VoiceThresholdDb;
        LimiterEnabled = _settings.LimiterEnabled;
        _engine.Mixer.Limiter.Enabled = LimiterEnabled;
        NoiseReductionEnabled = _settings.NoiseReductionEnabled && IsNoiseReductionAvailable;
        _engine.NoiseReductionEnabled = NoiseReductionEnabled;
        _lastMaskStyle = _settings.VoiceMaskStyle;
        Playlist.CrossfadeSeconds = _settings.CrossfadeSeconds;
        SelectedEncoder = EncoderCatalog.Find(_settings.EncoderId);
        RecordingFolder = _settings.RecordingFolder;
        RecordStems = _settings.RecordStems;
        NormalizeOnStop = _settings.NormalizeOnStop;
        BackupRecording = _settings.BackupRecording;

        Playlist.AddFiles(_settings.Playlist.Where(File.Exists));
        LoadJingleBanks();

        Browser.Navigate(_settings.BrowseFolder is { } folder && Directory.Exists(folder)
            ? folder
            : AppSettings.MusicFolder);

        Edit.Initialize();
        _initialized = true;
        SelectedOutput = Pick(OutputDevices, _settings.OutputDeviceId, _devices.DefaultOutputId);
        LoadMicrophones();
        InputToAdd = InputDevices.FirstOrDefault(d => _microphoneStrips.All(m => m.DeviceId != d.Id));
        _ = RefreshLoopAsync();
        _ = CheckForUpdateAsync();
    }

    /// <summary>Updates meters and clocks; continues on the UI thread that called <see cref="Initialize"/>.</summary>
    private async Task RefreshLoopAsync()
    {
        while (await _timer.WaitForNextTickAsync())
        {
            Refresh();
        }
    }

    partial void OnSelectedOutputChanged(AudioDevice? value)
    {
        if (!_initialized) return;
        try
        {
            if (value is null) _engine.StopOutput();
            else _engine.StartOutput(_devices, value.Id);
        }
        catch (Exception ex)
        {
            StatusMessage = Loc.F("Main_OutputOpenFailed", ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(CanAddMicrophone))]
    private void AddMicrophone()
    {
        if (InputToAdd is { } device) AddMicrophone(device, new MicrophoneSettings { DeviceId = device.Id });
        InputToAdd = null;
    }

    private bool CanAddMicrophone() => IsIdle && InputToAdd is { } device && _microphoneStrips.All(m => m.DeviceId != device.Id);

    private void AddMicrophone(AudioDevice device, MicrophoneSettings saved)
    {
        try
        {
            var microphone = _devices.OpenInput(device.Id);
            microphone.Stopped += (_, ex) =>
            {
                if (ex is not null) _ui.Post(_ => StatusMessage = Loc.F("Main_MicStopped", device.Name, ex.Message), null);
            };
            int number = NextMicrophoneNumber();
            var channel = _engine.AddMicrophone(microphone, Loc.F("Main_MicName", number));
            var strip = new ChannelStripViewModel(channel, device.Name, RemoveMicrophone)
            {
                MicrophoneNumber = number,
                NameSource = () => Loc.F("Main_MicName", number),
                DeviceId = device.Id,
                Volume = saved.Volume,
                MonitorEnabled = saved.MonitorEnabled,
                MaskChanged = OnMicrophoneMaskChanged,
            };
            strip.Mask = MaskOption.For(saved.Mask ?? (saved.Masked ? _settings.VoiceMaskStyle : null));
            _microphoneStrips.Add(strip);
            Channels.Insert(_microphoneStrips.Count - 1, strip);
        }
        catch (Exception ex)
        {
            StatusMessage = Loc.F("Main_MicOpenFailed", device.Name, ex.Message);
        }

        AddMicrophoneCommand.NotifyCanExecuteChanged();
    }

    private void RemoveMicrophone(ChannelStripViewModel strip)
    {
        if (!IsIdle)
        {
            StatusMessage = Loc.T("Main_CannotRemoveMic");
            return;
        }

        _engine.RemoveMicrophone(strip.Channel);
        _microphoneStrips.Remove(strip);
        Channels.Remove(strip);
        NotifyMaskChanged();
        AddMicrophoneCommand.NotifyCanExecuteChanged();
    }

    private int NextMicrophoneNumber()
    {
        for (int n = 1; ; n++)
        {
            if (_microphoneStrips.All(m => m.MicrophoneNumber != n)) return n;
        }
    }

    private void LoadMicrophones()
    {
        var saved = _settings.Microphones;
        if (saved.Count == 0)
        {
            // Settings from the first versions had one microphone; a fresh install uses the default device.
            var id = _settings.InputDeviceId ?? _devices.DefaultInputId;
            if (id is not null) saved = [new MicrophoneSettings { DeviceId = id, Volume = _settings.MicrophoneVolume }];
        }

        foreach (var microphone in saved)
        {
            if (InputDevices.FirstOrDefault(d => d.Id == microphone.DeviceId) is { } device)
            {
                AddMicrophone(device, microphone);
            }
        }
    }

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

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void StartRecording()
    {
        if (!_engine.IsOutputRunning)
        {
            StatusMessage = Loc.T("Main_NeedOutputToRecord");
            return;
        }

        _checkCancel?.Cancel();

        RecordingTarget? mix = null;
        Dictionary<MixerChannel, RecordingTarget>? stems = null;
        RecordingTarget? backup = null;
        PendingNormalization? pending = null;
        bool started = false;
        try
        {
            Directory.CreateDirectory(RecordingFolder);
            var name = $"podcast-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}";
            var encoder = SelectedEncoder.Create();
            var finalPath = Path.Combine(RecordingFolder, name + encoder.FileExtension);
            if (NormalizeOnStop)
            {
                // Capture the mix losslessly first; the final file is written after measuring it.
                mix = new RecordingTarget(Path.Combine(RecordingFolder, name + ".tmp.wav"), new WavEncoder(floatingPoint: true));
                pending = new PendingNormalization(mix.Path, new RecordingTarget(finalPath, encoder));
            }
            else
            {
                mix = new RecordingTarget(finalPath, encoder);
            }

            stems = RecordStems ? StemTargets(Path.Combine(RecordingFolder, name + " " + Loc.T("Main_StemsFolderSuffix"))) : null;
            string? backupError = null;
            backup = BackupRecording ? BackupTarget(name, out backupError) : null;
            _engine.Recorder.Start(mix, stems, backup);
            started = true;
            _pendingNormalization = pending;
            MarkerCount = 0;
            _engine.Loudness.ResetIntegrated();
            StatusMessage = Loc.F("Main_RecordingTo", finalPath) + (stems is null ? "" : Loc.F("Main_RecordingStems", stems.Count))
                + (_engine.Recorder.BackupPath is not null ? Loc.T("Main_RecordingBackup")
                    : (backupError ?? _engine.Recorder.BackupError?.Message) is { } error ? Loc.F("Main_BackupFailed", error) : "");
        }
        catch (Exception ex)
        {
            if (!started)
            {
                mix?.Encoder.Cancel();
                pending?.Final.Encoder.Cancel();
                backup?.Encoder.Cancel();
                if (stems is not null) foreach (var stem in stems.Values) stem.Encoder.Cancel();
            }

            StatusMessage = Loc.F("Main_StartFailed", ex.Message);
        }

        RecordingState = _engine.Recorder.State;
    }

    [RelayCommand(CanExecute = nameof(CanPause))]
    private void TogglePause()
    {
        if (IsPaused) _engine.Recorder.Resume();
        else _engine.Recorder.Pause();
        RecordingState = _engine.Recorder.State;
    }

    [RelayCommand(CanExecute = nameof(CanStop))]
    private async Task StopRecording()
    {
        StatusMessage = Loc.T("Main_Closing");
        string? path;
        try
        {
            // Off the UI thread: closing can take a while (WMA converts the whole file at the end).
            path = await Task.Run(_engine.Recorder.StopAsync);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            _pendingNormalization?.Final.Encoder.Dispose();
            _pendingNormalization = null;
            RecordingState = _engine.Recorder.State;
            StatusMessage = ex.Message;
            return;
        }

        var pending = _pendingNormalization;
        _pendingNormalization = null;
        var stems = _engine.Recorder.StemPaths;
        var chapters = Chapters.FromMarkers(_engine.Recorder.Markers, n => Loc.F("Main_ChapterTitle", n));
        if (pending is null)
        {
            RecordingState = _engine.Recorder.State;
            LastRecordingPath = path;
            StatusMessage = path is null ? null : Loc.F("Main_Saved", path);
            if (path is not null)
            {
                await WriteTagsAsync(path, stems);
                await WriteChaptersAsync(path, stems, chapters);
            }

            StartPostRecordingTasks(path);
            return;
        }

        IsNormalizing = true;
        RecordingState = _engine.Recorder.State;
        double measured = _engine.Loudness.IntegratedLufs;
        double gain = Normalizer.GainFor(measured);
        var progress = new Progress<double>(p => StatusMessage = Loc.F("Main_Normalizing", p * 100));
        try
        {
            await Normalizer.NormalizeAsync(pending.CapturePath, pending.Final, gain, progress);
            File.Delete(pending.CapturePath);
            LastRecordingPath = pending.Final.Path;
            StatusMessage = Loc.F("Main_SavedNormalized", pending.Final.Path, FormatLufs(measured), Normalizer.PodcastTargetLufs, gain);
            await WriteTagsAsync(pending.Final.Path, stems);
            await WriteChaptersAsync(pending.Final.Path, stems, chapters);
            StartPostRecordingTasks(pending.Final.Path);
        }
        catch (Exception ex)
        {
            LastRecordingPath = pending.CapturePath;
            StatusMessage = Loc.F("Main_NormalizeFailed", pending.CapturePath, ex.Message);
        }
        finally
        {
            IsNormalizing = false;
        }
    }

    /// <summary>Drops a chapter marker at the current point of the recording (Ctrl+B).</summary>
    [RelayCommand(CanExecute = nameof(CanStop))]
    private void AddChapterMarker()
    {
        if (_engine.Recorder.AddMarker() is not { } time) return;
        MarkerCount = _engine.Recorder.Markers.Count;
        // Chapter 1 is the opening, so the first marker starts chapter 2.
        int number = Chapters.FromMarkers(_engine.Recorder.Markers, n => "").Count;
        StatusMessage = Loc.F("Main_ChapterAdded", Math.Max(number, 1), time.ToString(@"hh\:mm\:ss"));
    }

    /// <summary>
    /// Writes the chapters into the finished file and its tracks, after the tags (so writing tags
    /// cannot drop them) and after normalizing or converting, which make a new file.
    /// </summary>
    private async Task WriteChaptersAsync(string path, IReadOnlyList<string> stems, IReadOnlyList<Chapter> chapters)
    {
        if (chapters.Count == 0 || !File.Exists(path)) return;
        var saved = StatusMessage;
        if (!Chapters.IsSupported(path))
        {
            StatusMessage = $"{saved} · {Loc.T("Main_ChaptersNotSupported")}";
            return;
        }

        try
        {
            await Task.Run(() =>
            {
                foreach (var file in stems.Where(File.Exists).Prepend(path)) Chapters.Write(file, chapters);
            });
            StatusMessage = $"{saved} · {Loc.F("Main_ChaptersWritten", chapters.Count)}";
        }
        catch (IOException ex)
        {
            StatusMessage = $"{saved} · {ex.Message}";
        }
    }

    /// <summary>Writes "Dosya bilgileri" into the finished file (after WMA conversion and normalizing) and its tracks.</summary>
    private async Task WriteTagsAsync(string path, IReadOnlyList<string> stems)
    {
        if (!File.Exists(path)) return;
        var saved = StatusMessage;
        var result = await Tags.ApplyToRecordingAsync(path, stems);
        StatusMessage = $"{saved} · {result}";
    }

    /// <summary>
    /// Starts post-recording transcript and auto-edit. Runs them sequentially when both use local
    /// Whisper so they do not download or load the model into memory at the same time.
    /// </summary>
    private void StartPostRecordingTasks(string? path)
    {
        if (path is null || !File.Exists(path)) return;
        bool transcribe = Ai.TranscribeOnStop;
        bool autoEdit = Edit.AutoEditOnStop;
        if (transcribe && autoEdit
            && Ai.TranscriptionProvider == SpeechProviders.LocalWhisper
            && (Edit.DetectFillers || Edit.DetectRepeats))
        {
            _ = RunPostRecordingSequentiallyAsync(path);
            return;
        }

        if (transcribe) _ = Ai.TranscribeAsync(path);
        if (autoEdit) Edit.RecordingFinished(path);
    }

    private async Task RunPostRecordingSequentiallyAsync(string path)
    {
        await Edit.RecordingFinishedAsync(path);
        if (!_disposed && Ai.TranscribeOnStop && File.Exists(path))
        {
            await Ai.TranscribeAsync(path);
        }
    }

    [RelayCommand]
    private void ChooseRecordingFolder()
    {
        if (_dialogs.PickFolder(RecordingFolder) is { } folder) RecordingFolder = folder;
    }

    [RelayCommand]
    private void OpenRecordingFolder()
    {
        Directory.CreateDirectory(RecordingFolder);
        RevealInFolder(RecordingFolder, LastRecordingPath is { } path && File.Exists(path) ? path : null);
    }

    /// <summary>Opens <paramref name="folder"/> in the file manager, with <paramref name="file"/> selected where the platform can.</summary>
    internal static void RevealInFolder(string folder, string? file)
    {
        if (OperatingSystem.IsWindows())
        {
            var target = file is not null ? $"/select,\"{file}\"" : $"\"{folder}\"";
            Process.Start(new ProcessStartInfo("explorer.exe", target) { UseShellExecute = true });
        }
        else if (OperatingSystem.IsMacOS())
        {
            Process.Start("open", file is not null ? ["-R", file] : [folder]);
        }
        else
        {
            Process.Start("xdg-open", [folder]);
        }
    }

    /// <summary>One file per mixer channel, named after the channel, in its own folder.</summary>
    private Dictionary<MixerChannel, RecordingTarget> StemTargets(string folder)
    {
        Directory.CreateDirectory(folder);
        var invalid = Path.GetInvalidFileNameChars();
        return _engine.Mixer.Channels.ToDictionary(
            channel => channel,
            channel =>
            {
                var encoder = SelectedEncoder.Create();
                var fileName = new string(channel.Name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
                return new RecordingTarget(Path.Combine(folder, fileName + encoder.FileExtension), encoder);
            });
    }

    /// <summary>
    /// The safety copy, in a folder of its own next to the recordings so it is not mistaken for
    /// the recording itself. Null (no backup) when the folder cannot be made.
    /// </summary>
    private RecordingTarget? BackupTarget(string name, out string? error)
    {
        error = null;
        try
        {
            var folder = Path.Combine(RecordingFolder, Loc.T("Main_BackupFolder"));
            Directory.CreateDirectory(folder);
            var encoder = new BackupEncoder();
            return new RecordingTarget(Path.Combine(folder, name + encoder.FileExtension), encoder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = ex.Message;
            return null;
        }
    }

    private bool CanPause() => RecordingState != RecorderState.Idle;

    private bool CanStop() => RecordingState != RecorderState.Idle;

    private void Refresh()
    {
        foreach (var channel in Channels) channel.Meter.Refresh();
        MasterMeter.Refresh();
        Playlist.Refresh();
        Live.Refresh();
        ElapsedText = _engine.Recorder.Elapsed.ToString(@"hh\:mm\:ss");
        IsVoiceDetected = _engine.IsVoiceDetected;
        IsLimiting = _engine.Mixer.Limiter.ReadAndResetReductionDb() < -0.5;

        // Loudness changes slowly; the integrated value is also costlier to compute.
        if (++_refreshTicks % 5 == 0) MomentaryLoudnessText = FormatLufs(_engine.Loudness.MomentaryLufs);
        if (_refreshTicks % 20 == 0) IntegratedLoudnessText = FormatLufs(_engine.Loudness.IntegratedLufs);
    }

    private static string FormatLufs(double lufs) => double.IsFinite(lufs) && lufs > -70 ? $"{lufs:0.0} LUFS" : "–";

    private void LoadJingleBanks()
    {
        var banks = _settings.JingleBanks;
        if (banks.Count == 0)
        {
            // Settings from the first version had a single 4x4 grid.
            banks = [new JingleBankSettings { Name = Loc.T("Pad_DefaultTab"), Slots = _settings.Jingles ?? [] }];
        }

        foreach (var saved in banks)
        {
            var bank = Jingles.AddBank(saved.Name, saved.Rows, saved.Columns);
            foreach (var slot in saved.Slots)
            {
                if (slot.Index >= 0 && slot.Index < bank.Cells.Count && File.Exists(slot.FilePath))
                {
                    bank.Cells[slot.Index].Assign(slot.FilePath);
                }
            }
        }
    }

    private static AudioDevice? Pick(IReadOnlyList<AudioDevice> devices, string? savedId, string? defaultId) =>
        devices.FirstOrDefault(d => d.Id == savedId)
        ?? devices.FirstOrDefault(d => d.Id == defaultId)
        ?? devices.FirstOrDefault();

    public void Dispose()
    {
        _disposed = true;
        _checkCancel?.Cancel();
        _timer.Dispose();
        if (RecordingState != RecorderState.Idle)
        {
            try
            {
                _engine.Recorder.StopAsync().GetAwaiter().GetResult();
                if (_pendingNormalization is { } pending)
                {
                    // Closing mid-recording: finish the file before exiting.
                    var gain = Normalizer.GainFor(_engine.Loudness.IntegratedLufs);
                    Normalizer.NormalizeAsync(pending.CapturePath, pending.Final, gain).GetAwaiter().GetResult();
                    File.Delete(pending.CapturePath);
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or UnauthorizedAccessException)
            {
                // The app is closing; the encoder already kept what it could (WMA falls back to WAV).
            }
        }

        Ai.Dispose();
        Edit.Dispose();
        SaveSettings();
        _engine.Dispose();
        _devices.Dispose();
    }

    private void SaveSettings()
    {
        _settings.InputDeviceId = null;
        _settings.Microphones = _microphoneStrips
            .Select(m => new MicrophoneSettings { DeviceId = m.DeviceId!, Volume = m.Volume, MonitorEnabled = m.MonitorEnabled, Mask = m.Mask.Style })
            .ToList();
        _settings.RecordStems = RecordStems;
        _settings.NormalizeOnStop = NormalizeOnStop;
        _settings.BackupRecording = BackupRecording;
        _settings.OutputDeviceId = SelectedOutput?.Id;
        _settings.EncoderId = SelectedEncoder.Id;
        _settings.RecordingFolder = RecordingFolder;
        _settings.BrowseFolder = Browser.CurrentFolder;
        _settings.MusicVolume = _engine.MusicChannel.Volume;
        _settings.JingleVolume = _engine.JingleChannel.Volume;
        _settings.MasterVolume = MasterVolume;
        _settings.MonitorVolume = MonitorVolume;
        _settings.AutoAdvance = Playlist.AutoAdvance;
        _settings.CrossfadeSeconds = Playlist.CrossfadeSeconds;
        _settings.DuckingEnabled = DuckingEnabled;
        _settings.DuckLevelDb = DuckLevelDb;
        _settings.DuckingMode = SelectedDuckingMode?.Mode ?? DuckingMode.WhileMicrophoneLive;
        _settings.VoiceThresholdDb = VoiceThresholdDb;
        _settings.LimiterEnabled = LimiterEnabled;
        if (IsNoiseReductionAvailable) _settings.NoiseReductionEnabled = NoiseReductionEnabled;
        _settings.VoiceMaskStyle = _lastMaskStyle;
        _settings.Playlist = Playlist.Items.Select(i => i.FilePath).ToList();
        Ai.SaveTo(_settings.Ai);
        Tags.SaveTo(_settings.Tags);
        Edit.SaveTo(_settings.Edit);
        _settings.Theme = SelectedTheme.Theme;
        _settings.Language = SelectedLanguage.Code;
        _settings.Jingles = null;
        _settings.JingleBanks = Jingles.Banks
            .Select(b => new JingleBankSettings
            {
                Name = b.Name,
                Rows = b.Rows,
                Columns = b.Columns,
                Slots = b.Cells
                    .Where(c => c.FilePath is not null)
                    .Select(c => new JingleSlot { Index = c.Index, FilePath = c.FilePath! })
                    .ToList(),
            })
            .ToList();

        try
        {
            _settingsStore.Save(_settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Losing settings is not worth crashing on exit.
        }
    }
}
