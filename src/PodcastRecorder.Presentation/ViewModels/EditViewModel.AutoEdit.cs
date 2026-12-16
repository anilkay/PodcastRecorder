using System.IO;
using CommunityToolkit.Mvvm.Input;
using PodcastRecorder.App.Localization;
using PodcastRecorder.Audio.Editing;
using PodcastRecorder.Audio.Recording;

namespace PodcastRecorder.App.ViewModels;

public partial class EditViewModel
{
    private bool CanAutoEdit() => SourcePath is not null && !IsBusy && SelectedAutoEncoder is not null;

    /// <summary>
    /// The one-button edit: finds the cuts, takes all of them out without asking, cleans and
    /// levels the recording, puts the intro and outro around it and writes a file ready to publish.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanAutoEdit))]
    private async Task AutoEdit()
    {
        if (SourcePath is not { } path || SelectedAutoEncoder is not { } format) return;

        IsAutoEditing = true;
        try
        {
            if (!await FindCutsAsync(path, silencesIfWhisperFails: true)) return;
            var whisperProblem = _whisperProblem;

            var preset = CurrentLoudness;
            var options = new MasterOptions
            {
                ReduceNoise = ReduceNoise && IsNoiseReductionAvailable,
                Mask = Mask.Style,
                Normalize = NormalizeLoudness,
                TargetLufs = preset.TargetLufs,
                Level = LevelVoice,
                IntroPath = ExistingFile(IntroPath),
                OutroPath = ExistingFile(OutroPath),
            };
            var regions = Regions();
            IsExporting = true;
            Progress = 0;
            Status = Loc.T("Edit_AutoWriting");
            _work = new CancellationTokenSource();
            var progress = new Progress<double>(p =>
            {
                Progress = p;
                Status = Loc.F("Edit_AutoProgress", p * 100);
            });
            var encoder = format.Create();
            options = options with { CeilingDb = preset.LimiterCeilingDb(IsLossy(encoder.FileExtension)) };
            var target = new RecordingTarget(EditExporter.EditedPath(path, encoder.FileExtension, EpisodeMaster.Suffix), encoder);
            // Progress<T> posts its reports, so one can still arrive after the export is over.
            string? done = null;
            try
            {
                var result = await EpisodeMaster.ExportAsync(path, target, regions, options, progress, _work.Token);
                LastExportPath = result.Path;
                string loudness;
                if (!double.IsFinite(result.MeasuredLufs)) loudness = "";
                else if (options.Normalize || options.Level) loudness = Loc.F("Edit_AutoLoudness", result.MeasuredLufs, result.FinalLufs);
                else loudness = Loc.F("Edit_AutoLoudnessKept", result.MeasuredLufs);
                done = Loc.F("Edit_AutoDone", result.Path, regions.Count, FormatTime(result.Removed), FormatTime(result.Length), loudness);
                if (whisperProblem is not null) done += " " + Loc.F("Edit_AutoNoWhisper", whisperProblem);
                if (IsLossy(path) && IsLossy(result.Path)) done += " " + Loc.T("Edit_AutoLossySource");
            }
            catch (OperationCanceledException)
            {
                done = Loc.T("Edit_ExportCanceled");
            }
            catch (Exception ex)
            {
                done = Loc.F("Edit_ExportFailed", ex.Message);
            }
            finally
            {
                encoder.Dispose();
                _work.Dispose();
                _work = null;
                IsExporting = false;
                Progress = 0;
                // After any report still queued on the UI thread.
                _ui.Post(_ => Status = done, null);
            }
        }
        finally
        {
            IsAutoEditing = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void ChooseIntro()
    {
        if (_dialogs.PickAudioFiles(multiple: false) is [var path]) IntroPath = path;
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private void ChooseOutro()
    {
        if (_dialogs.PickAudioFiles(multiple: false) is [var path]) OutroPath = path;
    }

    [RelayCommand]
    private void ClearIntro() => IntroPath = null;

    [RelayCommand]
    private void ClearOutro() => OutroPath = null;

    /// <summary>MP3, M4A and WMA lose a little with every encode; WAV and FLAC do not.</summary>
    internal static bool IsLossy(string path) => Path.GetExtension(path).ToLowerInvariant() is ".mp3" or ".m4a" or ".aac" or ".wma" or ".ogg" or ".opus";

    private static string? ExistingFile(string? path) => !string.IsNullOrWhiteSpace(path) && File.Exists(path) ? path : null;
}
