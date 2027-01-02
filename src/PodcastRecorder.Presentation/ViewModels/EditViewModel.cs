using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PodcastRecorder.App.Localization;
using PodcastRecorder.App.Services;
using PodcastRecorder.Audio;
using PodcastRecorder.Audio.Editing;
using PodcastRecorder.Audio.Masking;
using PodcastRecorder.Audio.Recording;
using PodcastRecorder.Audio.Sources;

namespace PodcastRecorder.App.ViewModels;

public sealed record EditViewModelSources(
    Func<string> RecordingFolder, Func<string> WhisperModel, Func<string> Language, Func<bool> IsOutputRunning);

/// <summary>
/// "Düzenle": finds long silences and filler sounds in a recording, lets the user pick which go,
/// previews them and writes an edited copy next to the original (and its tracks, in sync).
/// </summary>
public sealed partial class EditViewModel : ObservableObject, IDisposable
{
    private readonly EditSettings _settings;
    private readonly Func<string> _recordingFolder;
    private readonly Func<string> _whisperModel;
    private readonly Func<string> _language;
    private readonly Func<bool> _isOutputRunning;
    private readonly PreviewPlayer _preview;
    private readonly IFileDialogs _dialogs;
    private readonly IShellService _shell;
    private readonly SynchronizationContext _ui;
    private CancellationTokenSource? _work;
    private TimeSpan _length;
    private bool _bulkChange;
    private string? _whisperProblem;

    public EditViewModel(EditSettings settings, EditViewModelSources sources,
        PreviewPlayer preview, IFileDialogs dialogs, IShellService shell, SynchronizationContext ui)
    {
        _settings = settings;
        _recordingFolder = sources.RecordingFolder;
        _whisperModel = sources.WhisperModel;
        _language = sources.Language;
        _preview = preview;
        _isOutputRunning = sources.IsOutputRunning;
        _dialogs = dialogs;
        _shell = shell;
        _ui = ui;

        SilenceThresholdDb = settings.SilenceThresholdDb;
        MinimumSilenceSeconds = settings.MinimumSilenceSeconds;
        KeptGapSeconds = settings.KeptGapSeconds;
        DetectFillers = settings.DetectFillers;
        FillerWords = settings.FillerWords;
        IncludeStems = settings.IncludeStems;
        ReduceNoise = settings.ReduceNoise && IsNoiseReductionAvailable;
        // 0.0.18 kept only on/off, with the record bar's style (Kalın unless changed).
        Mask = MaskOption.For(settings.Mask ?? (settings.MaskVoice ? VoiceMaskStyle.Deep : null));
        DetectRepeats = settings.DetectRepeats;
        BreathReduceDb = Math.Clamp(settings.BreathReduceDb, -40, -1);
        BreathOptions =
        [
            new BreathOption(BreathAction.Off, Loc.T("Edit_BreathOff")),
            new BreathOption(BreathAction.Reduce, Loc.F("Edit_BreathReduce", BreathReduceDb)),
            new BreathOption(BreathAction.Cut, Loc.T("Edit_BreathCut")),
        ];
        SelectedBreathOption = BreathOptions.FirstOrDefault(o => string.Equals(o.Action.ToString(), settings.BreathAction, StringComparison.OrdinalIgnoreCase))
            ?? BreathOptions[1];
        NormalizeLoudness = settings.NormalizeLoudness;
        LevelVoice = settings.LevelVoice;
        RepairVoice = settings.RepairVoice;
        LoudnessPresets = [.. LoudnessPreset.All.Select(p => new LoudnessPresetOption(p.Id, PresetName(p))),
            new LoudnessPresetOption(LoudnessPreset.CustomId, Loc.T("Edit_PresetCustom"))];
        CustomLufs = LoudnessPreset.Custom(settings.CustomLufs).TargetLufs;
        SelectedLoudnessPreset = LoudnessPresets.First(o => o.Id == LoudnessPreset.Find(settings.LoudnessPreset).Id);
        AutoEditOnStop = settings.AutoEditOnStop;
        IntroPath = ExistingFile(settings.IntroPath);
        OutroPath = ExistingFile(settings.OutroPath);
        SelectedAutoEncoder = EncoderCatalog.Find(settings.AutoEncoderId);
        _preview.Ended += (_, _) => _ui.Post(_ =>
        {
            if (!_preview.IsPlaying) IsPreviewing = false;
        }, null);
    }

    public static IReadOnlyList<EncoderOption> Encoders => EncoderCatalog.All;

    public ObservableCollection<CutItemViewModel> Cuts { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SourceName), nameof(HasSource))]
    [NotifyCanExecuteChangedFor(nameof(AnalyzeCommand), nameof(AutoEditCommand))]
    public partial string? SourcePath { get; set; }

    public string SourceName => SourcePath is null ? Loc.T("Edit_NoRecording") : Path.GetFileName(SourcePath);

    public bool HasSource => SourcePath is not null;

    /// <summary>The separate tracks recorded with <see cref="SourcePath"/>, if it was a multitrack recording.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStems), nameof(StemsText))]
    public partial IReadOnlyList<string> Stems { get; set; } = [];

    public bool HasStems => Stems.Count > 0;

    public string StemsText => Loc.F("Edit_IncludeStems", Stems.Count);

    [ObservableProperty]
    public partial bool IncludeStems { get; set; }

    /// <summary>Also clean the edited copy with RNNoise; with no cuts ticked, the copy is only cleaned.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    public partial bool ReduceNoise { get; set; }

    public bool IsNoiseReductionAvailable => AudioEngine.IsNoiseReductionAvailable;

    public bool CanChangeReduceNoise => IsIdle && IsNoiseReductionAvailable;

    public string ReduceNoiseTip => Loc.T(IsNoiseReductionAvailable ? "Edit_ReduceNoiseTip" : "Main_NoiseReductionUnavailable");

    public IReadOnlyList<MaskOption> MaskOptions => MaskOption.All;

    /// <summary>Also disguise the voice in the edited copy (and in the automatic edit); with no cuts ticked, the copy is only masked.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    public partial MaskOption Mask { get; set; } = MaskOption.None;

    partial void OnMaskChanged(MaskOption oldValue, MaskOption newValue)
    {
        // A combo box clears its selection while its items are replaced (a language switch).
        if ((object?)newValue is null) Mask = oldValue ?? MaskOption.None;
    }

    [ObservableProperty]
    public partial double SilenceThresholdDb { get; set; }

    [ObservableProperty]
    public partial double MinimumSilenceSeconds { get; set; }

    [ObservableProperty]
    public partial double KeptGapSeconds { get; set; }

    [ObservableProperty]
    public partial bool DetectFillers { get; set; }

    [ObservableProperty]
    public partial string FillerWords { get; set; }

    /// <summary>Also look for phrases said twice in a row and words started over.</summary>
    [ObservableProperty]
    public partial bool DetectRepeats { get; set; }

    /// <summary>Leave the breaths between words alone, turn them down, or cut them.</summary>
    public IReadOnlyList<BreathOption> BreathOptions { get; }

    [ObservableProperty]
    public partial BreathOption? SelectedBreathOption { get; set; }

    /// <summary>Breaths found are listed whatever is picked; this decides what the export does with them.</summary>
    partial void OnSelectedBreathOptionChanged(BreathOption? value) => CutsChanged();

    private BreathAction Breaths => SelectedBreathOption?.Action ?? BreathAction.Off;

    /// <summary>How far a reduced breath is turned down, in dB.</summary>
    public double BreathReduceDb { get; }

    /// <summary>Automatic edit: bring the speech to the loudness of <see cref="SelectedLoudnessPreset"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChangeLoudness))]
    public partial bool NormalizeLoudness { get; set; }

    /// <summary>The platforms the automatic edit can aim its loudness at, then "Custom".</summary>
    public IReadOnlyList<LoudnessPresetOption> LoudnessPresets { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomLoudness))]
    public partial LoudnessPresetOption? SelectedLoudnessPreset { get; set; }

    public bool IsCustomLoudness => SelectedLoudnessPreset?.Id == LoudnessPreset.CustomId;

    /// <summary>The loudness of the "Custom" preset, in LUFS.</summary>
    [ObservableProperty]
    public partial double CustomLufs { get; set; }

    public bool CanChangeLoudness => IsIdle && NormalizeLoudness;

    /// <summary>What the chosen preset stands for, with a custom loudness filled in.</summary>
    public LoudnessPreset CurrentLoudness => LoudnessPreset.Find(SelectedLoudnessPreset?.Id, CustomLufs);

    private static string PresetName(LoudnessPreset preset) => preset.Id switch
    {
        "youtube" => "YouTube",
        "spotify" => "Spotify",
        "apple" => "Apple Podcasts",
        _ => Loc.T("Edit_PresetBroadcast"),
    } + string.Format(CultureInfo.InvariantCulture, " · {0:0} LUFS", preset.TargetLufs);

    /// <summary>Automatic edit: raise quiet passages and lower loud ones.</summary>
    [ObservableProperty]
    public partial bool LevelVoice { get; set; }

    /// <summary>Automatic edit: fix what a poor microphone did to the recording.</summary>
    [ObservableProperty]
    public partial bool RepairVoice { get; set; }

    /// <summary>Start the automatic edit by itself when a recording is finished.</summary>
    [ObservableProperty]
    public partial bool AutoEditOnStop { get; set; }

    /// <summary>Automatic edit: music before the recording, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IntroName), nameof(HasIntro))]
    public partial string? IntroPath { get; set; }

    public string IntroName => IntroPath is null ? Loc.T("Edit_NoMusic") : Path.GetFileName(IntroPath);

    public bool HasIntro => IntroPath is not null;

    /// <summary>Automatic edit: music after the recording, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OutroName), nameof(HasOutro))]
    public partial string? OutroPath { get; set; }

    public string OutroName => OutroPath is null ? Loc.T("Edit_NoMusic") : Path.GetFileName(OutroPath);

    public bool HasOutro => OutroPath is not null;

    /// <summary>Format of the file the automatic edit writes.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AutoEditCommand))]
    public partial EncoderOption? SelectedAutoEncoder { get; set; }

    /// <summary>The automatic edit is running (it analyses, then writes).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy), nameof(IsIdle), nameof(CanChangeReduceNoise), nameof(CanChangeLoudness))]
    [NotifyCanExecuteChangedFor(nameof(AnalyzeCommand), nameof(ExportCommand), nameof(CancelCommand), nameof(ChooseFileCommand), nameof(AutoEditCommand), nameof(ChooseIntroCommand), nameof(ChooseOutroCommand))]
    public partial bool IsAutoEditing { get; set; }

    [ObservableProperty]
    public partial EncoderOption? SelectedEncoder { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy), nameof(IsIdle), nameof(CanChangeReduceNoise), nameof(CanChangeLoudness))]
    [NotifyCanExecuteChangedFor(nameof(AnalyzeCommand), nameof(ExportCommand), nameof(CancelCommand), nameof(ChooseFileCommand), nameof(AutoEditCommand), nameof(ChooseIntroCommand), nameof(ChooseOutroCommand))]
    public partial bool IsAnalyzing { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBusy), nameof(IsIdle), nameof(CanChangeReduceNoise), nameof(CanChangeLoudness))]
    [NotifyCanExecuteChangedFor(nameof(AnalyzeCommand), nameof(ExportCommand), nameof(CancelCommand), nameof(ChooseFileCommand), nameof(AutoEditCommand), nameof(ChooseIntroCommand), nameof(ChooseOutroCommand))]
    public partial bool IsExporting { get; set; }

    public bool IsBusy => IsAnalyzing || IsExporting || IsAutoEditing;

    /// <summary>Settings can change only while nothing is running.</summary>
    public bool IsIdle => !IsBusy;

    [ObservableProperty]
    public partial double Progress { get; set; }

    [ObservableProperty]
    public partial string? Status { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StopPreviewCommand))]
    public partial bool IsPreviewing { get; set; }

    /// <summary>"12 cuts · 1:23 shorter (45:10 → 43:47)".</summary>
    [ObservableProperty]
    public partial string? SummaryText { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RevealExportCommand))]
    public partial string? LastExportPath { get; set; }

    /// <summary>The recording the cuts in <see cref="Cuts"/> were found in.</summary>
    private string? AnalyzedPath { get; set; }

    partial void OnSourcePathChanged(string? value)
    {
        StopPreview();
        Cuts.Clear();
        AnalyzedPath = null;
        SummaryText = null;
        Stems = value is null ? [] : FindStems(value);
        SelectedEncoder = DefaultEncoder(value);
        ExportCommand.NotifyCanExecuteChanged();
        ResetWaveform(value);
    }

    /// <summary>Picks the newest recording in the recording folder, so the tab opens ready to use.</summary>
    public void Initialize()
    {
        if (SourcePath is null) SourcePath = LatestRecording(_recordingFolder());
    }

    /// <summary>A recording just finished: edit it next, unless the user is busy with another one.</summary>
    public void UseRecording(string? path)
    {
        if (path is not null && File.Exists(path) && !IsBusy) SourcePath = path;
    }

    /// <summary>
    /// A recording is finished and its tags and chapters are written: with
    /// <see cref="AutoEditOnStop"/> on, the automatic edit starts on it without a click.
    /// </summary>
    public Task RecordingFinishedAsync(string? path)
    {
        if (!AutoEditOnStop || path is null || !File.Exists(path) || IsBusy) return Task.CompletedTask;
        SourcePath = path;
        return AutoEditCommand.CanExecute(null) ? AutoEditCommand.ExecuteAsync(null) : Task.CompletedTask;
    }

    public void RecordingFinished(string? path) => _ = RecordingFinishedAsync(path);

    private bool CanChooseFile() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanChooseFile))]
    private void ChooseFile()
    {
        if (_dialogs.PickAudioFiles(multiple: false) is [var path]) SourcePath = path;
    }

    public void SaveTo(EditSettings settings)
    {
        settings.SilenceThresholdDb = SilenceThresholdDb;
        settings.MinimumSilenceSeconds = MinimumSilenceSeconds;
        settings.KeptGapSeconds = KeptGapSeconds;
        settings.DetectFillers = DetectFillers;
        settings.FillerWords = FillerWords;
        settings.IncludeStems = IncludeStems;
        if (IsNoiseReductionAvailable) settings.ReduceNoise = ReduceNoise;
        settings.Mask = Mask.Style;
        settings.MaskVoice = false;
        settings.EncoderId = SelectedEncoder?.Id ?? settings.EncoderId;
        settings.DetectRepeats = DetectRepeats;
        settings.BreathAction = Breaths.ToString().ToLowerInvariant();
        settings.NormalizeLoudness = NormalizeLoudness;
        settings.LevelVoice = LevelVoice;
        settings.RepairVoice = RepairVoice;
        settings.LoudnessPreset = SelectedLoudnessPreset?.Id ?? settings.LoudnessPreset;
        settings.CustomLufs = CustomLufs;
        settings.AutoEditOnStop = AutoEditOnStop;
        settings.IntroPath = IntroPath;
        settings.OutroPath = OutroPath;
        settings.AutoEncoderId = SelectedAutoEncoder?.Id ?? settings.AutoEncoderId;
    }

    public void Dispose()
    {
        _work?.Cancel();
        _waveformWork?.Cancel();
        CancelPreview();
        _preview.Stop();
    }
}
