using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PodcastRecorder.App.Localization;
using PodcastRecorder.App.Services;
using PodcastRecorder.Audio;
using PodcastRecorder.Audio.Mixing;
using PodcastRecorder.Audio.Recording;

namespace PodcastRecorder.App.ViewModels;

/// <summary>The lossless capture of a recording and the file it becomes once normalized.</summary>
internal sealed record PendingNormalization(string CapturePath, RecordingTarget Final);

public partial class MainViewModel
{
    public IReadOnlyList<EncoderOption> Encoders => EncoderCatalog.All;

    /// <summary>When recording stops, bring the mix to -16 LUFS before writing the final file.</summary>
    [ObservableProperty]
    public partial bool NormalizeOnStop { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(StateText))]
    [NotifyCanExecuteChangedFor(nameof(StartRecordingCommand), nameof(TogglePauseCommand), nameof(StopRecordingCommand), nameof(AddMicrophoneCommand), nameof(ToggleCheckCommand))]
    public partial bool IsNormalizing { get; set; }

    /// <summary>Also write every mixer channel to its own file (multitrack).</summary>
    [ObservableProperty]
    public partial bool RecordStems { get; set; }

    /// <summary>Also write a small MP3 safety copy of the mix, in case the app or the computer stops mid-take.</summary>
    [ObservableProperty]
    public partial bool BackupRecording { get; set; } = true;

    [ObservableProperty]
    public partial EncoderOption SelectedEncoder { get; set; } = EncoderCatalog.Default;

    [ObservableProperty]
    public partial string RecordingFolder { get; set; } = "";

    [ObservableProperty]
    public partial string MomentaryLoudnessText { get; set; } = "–";

    [ObservableProperty]
    public partial string IntegratedLoudnessText { get; set; } = "–";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle), nameof(IsRecording), nameof(IsPaused), nameof(StateText), nameof(RecordButtonText), nameof(PauseButtonText))]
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

    partial void OnLastRecordingPathChanged(string? value)
    {
        Edit.UseRecording(value);
        Ai.Video.UseRecording(value);
    }

    public bool IsIdle => RecordingState == RecorderState.Idle && !IsNormalizing;

    public bool IsRecording => RecordingState == RecorderState.Recording;

    public bool IsPaused => RecordingState == RecorderState.Paused;

    public string StateText => IsNormalizing ? Loc.T("Studio_Processing") : RecordingState switch
    {
        RecorderState.Recording => Loc.T("Main_StateRecording"),
        RecorderState.Paused => Loc.T("Main_StatePaused"),
        _ => Loc.T("Main_StateReady"),
    };

    public string RecordButtonText => Loc.T(IsRecording ? "Main_RecordingButton" : "Main_Record");

    public string PauseButtonText => IsPaused ? Loc.T("Main_Resume") : Loc.T("Main_Pause");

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
            var encoder = SelectedEncoder.Create();
            var plan = RecordingPlan.Create(RecordingFolder, DateTime.Now, encoder.FileExtension, NormalizeOnStop, RecordStems, Loc.T("Main_StemsFolderSuffix"));
            (mix, pending, backup, stems) = CreateRecordingTargets(plan, encoder, out var backupError);
            _engine.Recorder.Start(mix, stems, backup);
            started = true;
            _pendingNormalization = pending;
            MarkerCount = 0;
            _engine.Loudness.ResetIntegrated();
            StatusMessage = RecordingStartedMessage(plan, stems, backupError);
        }
        catch (Exception ex)
        {
            if (!started) CancelRecordingTargets(mix, pending, backup, stems);
            StatusMessage = Loc.F("Main_StartFailed", ex.Message);
        }

        RecordingState = _engine.Recorder.State;
    }

    private (RecordingTarget Mix, PendingNormalization? Pending, RecordingTarget? Backup, Dictionary<MixerChannel, RecordingTarget>? Stems) CreateRecordingTargets(
        RecordingPlan plan, IAudioEncoder encoder, out string? backupError)
    {
        RecordingTarget? mix = null;
        PendingNormalization? pending = null;
        RecordingTarget? backup = null;
        Dictionary<MixerChannel, RecordingTarget>? stems = null;
        backupError = null;
        try
        {
            if (plan.NormalizeOnStop)
            {
                // Capture the mix losslessly first; the final file is written after measuring it.
                mix = new RecordingTarget(plan.MixPath, new WavEncoder(floatingPoint: true));
                pending = new PendingNormalization(mix.Path, new RecordingTarget(plan.FinalPath, encoder));
            }
            else
            {
                mix = new RecordingTarget(plan.FinalPath, encoder);
            }

            stems = plan.StemsFolder is not null ? StemTargets(plan.StemsFolder) : null;
            backup = BackupRecording ? BackupTarget(plan.Name, out backupError) : null;
            return (mix, pending, backup, stems);
        }
        catch
        {
            CancelRecordingTargets(mix, pending, backup, stems);
            throw;
        }
    }

    private static void CancelRecordingTargets(RecordingTarget? mix, PendingNormalization? pending,
        RecordingTarget? backup, Dictionary<MixerChannel, RecordingTarget>? stems)
    {
        mix?.Encoder.Cancel();
        pending?.Final.Encoder.Cancel();
        backup?.Encoder.Cancel();
        if (stems is not null) foreach (var stem in stems.Values) stem.Encoder.Cancel();
    }

    private string RecordingStartedMessage(RecordingPlan plan, Dictionary<MixerChannel, RecordingTarget>? stems, string? backupError)
    {
        var stemsText = stems is null ? "" : Loc.F("Main_RecordingStems", stems.Count);
        string backupText;
        if (_engine.Recorder.BackupPath is not null) backupText = Loc.T("Main_RecordingBackup");
        else if ((backupError ?? _engine.Recorder.BackupError?.Message) is { } error) backupText = Loc.F("Main_BackupFailed", error);
        else backupText = "";
        return Loc.F("Main_RecordingTo", plan.FinalPath) + stemsText + backupText;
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
            path = await Task.Run(_engine.Recorder.StopAsync, CancellationToken.None);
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
        var markers = _engine.Recorder.GetMarkers();
        var chapters = Chapters.FromMarkers(markers, n => Loc.F("Main_ChapterTitle", n));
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
            await Normalizer.NormalizeAsync(pending.CapturePath, pending.Final, gain, progress, CancellationToken.None);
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
        var markers = _engine.Recorder.GetMarkers();
        MarkerCount = markers.Count;
        // Chapter 1 is the opening, so the first marker starts chapter 2.
        int number = Chapters.FromMarkers(markers, n => "").Count;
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
            }, CancellationToken.None);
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
        _shell.RevealInFolder(RecordingFolder, LastRecordingPath is { } path && File.Exists(path) ? path : null);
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
}
