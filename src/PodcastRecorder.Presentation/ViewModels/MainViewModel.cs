using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using PodcastRecorder.App.Localization;
using PodcastRecorder.App.Services;
using PodcastRecorder.Audio;
using PodcastRecorder.Audio.Devices;
using PodcastRecorder.Audio.Mixing;
using PodcastRecorder.Audio.Recording;

namespace PodcastRecorder.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly AudioEngine _engine = new();
    private readonly IAudioBackend _devices;
    private readonly SettingsStore _settingsStore;
    private readonly AppSettings _settings;
    private readonly IFileDialogs _dialogs;
    private readonly IThemeService _theme;
    private readonly IShellService _shell;
    private readonly SynchronizationContext _ui;
    private readonly PeriodicTimer _timer = new(TimeSpan.FromMilliseconds(50));
    private readonly List<ChannelStripViewModel> _microphoneStrips = [];
    private bool _initialized;
    private bool _disposed;
    private int _refreshTicks;
    private long _shownElapsedSeconds = -1;
    private PendingNormalization? _pendingNormalization;

    /// <param name="audio">The sound system: WASAPI on Windows, PortAudio elsewhere; chosen by the app.</param>
    public MainViewModel(SettingsStore settingsStore, IFileDialogs dialogs, ILiveSettingsDialog liveDialog, IThemeService theme, IShellService shell, IAudioBackend audio)
    {
        _devices = audio;
        _settingsStore = settingsStore;
        _settings = settingsStore.Load();
        _dialogs = dialogs;
        _theme = theme;
        _shell = shell;
        _ui = SynchronizationContext.Current ?? new SynchronizationContext();

        Playlist = new PlaylistViewModel(_engine.Playlist, dialogs, _ui) { AutoAdvance = _settings.AutoAdvance };
        Jingles = new JinglePadViewModel(_engine.Jingles, dialogs, _ui);
        Browser = new FolderBrowserViewModel(dialogs, path => Playlist.AddFiles([path]));
        MasterMeter = new LevelMeterViewModel(_engine.Mixer.MasterMeter);
        Live = new LiveStreamViewModel(_engine.Live, _settings.Live, liveDialog, () => _engine.IsOutputRunning, _ui);
        Ai = new AiViewModel(_settings.Ai, () => RecordingFolder, Playlist, Jingles, dialogs, shell);
        Edit = new EditViewModel(_settings.Edit,
            new EditViewModelSources(() => RecordingFolder, () => Ai.WhisperModel, () => Ai.Language, () => _engine.IsOutputRunning),
            _engine.Preview, dialogs, shell, _ui);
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

    /// <summary>Workspace order: recording, editing, AI tools, settings.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMixerVisible))]
    public partial int SelectedTab { get; set; }

    /// <summary>The recording workspace owns the mixer.</summary>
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

    public static string HelpTitle => Loc.T("Help_Title");

    public static string HelpShortcuts => Loc.T("Help_Shortcuts");

    /// <summary>Opens the devices from the saved settings and starts the audio output.</summary>
    public void Initialize()
    {
        InputDevices = _devices.Inputs;
        OutputDevices = _devices.Outputs;
        OnPropertyChanged(nameof(InputDevices));
        OnPropertyChanged(nameof(OutputDevices));

        Channels.Add(new ChannelStripViewModel(_engine.MusicChannel)
        {
            Volume = _settings.MusicVolume,
            NameSource = () => Loc.T("Channel_Music"),
            ShortcutSource = () => Loc.T("Studio_MusicKeys"),
        });
        Channels.Add(new ChannelStripViewModel(_engine.JingleChannel)
        {
            Volume = _settings.JingleVolume,
            NameSource = () => Loc.T("Channel_Jingle"),
            ShortcutSource = () => Loc.T("Studio_JingleKeys"),
        });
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
        Ai.Video.UseRecording(Edit.SourcePath);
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
        while (await _timer.WaitForNextTickAsync(CancellationToken.None))
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        foreach (var channel in Channels) channel.Meter.Refresh();
        MasterMeter.Refresh();
        Playlist.Refresh();
        Live.Refresh();
        // The clock shows whole seconds: format it only when one has passed, not 20 times a second.
        var elapsed = _engine.Recorder.Elapsed;
        long seconds = (long)elapsed.TotalSeconds;
        if (seconds != _shownElapsedSeconds)
        {
            _shownElapsedSeconds = seconds;
            ElapsedText = elapsed.ToString(@"hh\:mm\:ss");
        }

        IsVoiceDetected = _engine.IsVoiceDetected;
        IsLimiting = _engine.Mixer.Limiter.ReadAndResetReductionDb() < -0.5;

        // Loudness changes slowly, so its texts are refreshed less often.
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
                    Normalizer.NormalizeAsync(pending.CapturePath, pending.Final, gain, cancellationToken: CancellationToken.None).GetAwaiter().GetResult();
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
            .Select(m => new MicrophoneSettings { DeviceId = m.DeviceId ?? "", Volume = m.Volume, MonitorEnabled = m.MonitorEnabled, Mask = m.Mask.Style })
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
                    .Select(c => new JingleSlot { Index = c.Index, FilePath = c.FilePath ?? "" })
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
