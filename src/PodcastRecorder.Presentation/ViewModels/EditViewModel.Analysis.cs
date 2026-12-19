using CommunityToolkit.Mvvm.Input;
using PodcastRecorder.App.Localization;
using PodcastRecorder.App.Services;
using PodcastRecorder.Audio.Editing;
using PodcastRecorder.Speech.Editing;
using PodcastRecorder.Speech.Fillers;

namespace PodcastRecorder.App.ViewModels;

public partial class EditViewModel
{
    private bool CanAnalyze() => SourcePath is not null && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanAnalyze))]
    private async Task Analyze()
    {
        if (SourcePath is { } path) await FindCutsAsync(path);
    }

    /// <summary>Fills <see cref="Cuts"/> with what can go from the recording.</summary>
    /// <returns>False if it failed or was cancelled; <see cref="Status"/> then says why.</returns>
    /// <param name="silencesIfWhisperFails">
    /// The automatic edit carries on with the silences alone when Whisper cannot run (no model and
    /// no internet, say); <see cref="_whisperProblem"/> then holds why.
    /// </param>
    private async Task<bool> FindCutsAsync(string path, bool silencesIfWhisperFails = false)
    {
        _whisperProblem = null;
        if (!File.Exists(path))
        {
            Status = Loc.F("Edit_FileMissing", path);
            return false;
        }

        StopPreview();
        IsAnalyzing = true;
        Cuts.Clear();
        InvalidateWaveform();
        SummaryText = null;
        Progress = 0;
        Status = Loc.T("Edit_FindingSilences");
        _work = new CancellationTokenSource();
        var token = _work.Token;
        var options = new CutAnalysisOptions
        {
            Silence = new SilenceOptions
            {
                ThresholdDb = SilenceThresholdDb,
                MinimumSilence = TimeSpan.FromSeconds(MinimumSilenceSeconds),
                KeptGap = TimeSpan.FromSeconds(KeptGapSeconds),
            },
            DetectFillers = DetectFillers,
            DetectRepeats = DetectRepeats,
            DetectBreaths = Breaths != BreathAction.Off,
            ReduceNoise = ReduceNoise && IsNoiseReductionAvailable,
            FillerWords = [.. FillerMatcher.ParseList(FillerWords)],
            WhisperModelFolder = SpeechProviders.WhisperModelFolder,
            WhisperModel = _whisperModel(),
            Language = _language(),
            SilencesIfWhisperFails = silencesIfWhisperFails,
        };
        var progress = new Progress<CutAnalysisProgress>(p =>
        {
            Progress = p.Fraction;
            Status = p.Stage switch
            {
                CutAnalysisStage.Speech => Loc.F("Ai_Progress", p.SpeechStage, (p.Fraction - 0.1) / 0.9 * 100),
                CutAnalysisStage.Breaths => Loc.T("Edit_FindingBreaths"),
                _ => Loc.T("Edit_FindingSilences"),
            };
        });

        try
        {
            var result = await CutAnalyzer.AnalyzeAsync(path, options, progress, token);
            _whisperProblem = result.WhisperProblem;
            var regions = result.Regions;
            _length = result.Length;
            if (WaveformLength <= TimeSpan.Zero) WaveformLength = result.Length;
            AnalyzedPath = path;
            foreach (var region in regions) Cuts.Add(new CutItemViewModel(region, this));
            CutsChanged();
            Status = Cuts.Count == 0
                ? Loc.T("Edit_NothingFound")
                : Loc.F("Edit_Found", regions.Count(r => r.Kind == CutKind.Silence), regions.Count(r => r.Kind == CutKind.Filler),
                    regions.Count(r => r.Kind == CutKind.Repeat), regions.Count(r => r.Kind == CutKind.Breath));
            return true;
        }
        catch (OperationCanceledException)
        {
            Cuts.Clear();
            Status = Loc.T("Edit_Canceled");
            return false;
        }
        catch (Exception ex)
        {
            Status = Loc.F("Edit_AnalyzeFailed", ex.Message);
            return false;
        }
        finally
        {
            _work.Dispose();
            _work = null;
            IsAnalyzing = false;
            Progress = 0;
        }
    }

    [RelayCommand(CanExecute = nameof(IsBusy))]
    private void Cancel() => _work?.Cancel();

    [RelayCommand]
    private void SelectSilences(string? on) => SetKind(CutKind.Silence, on == "true");

    [RelayCommand]
    private void SelectFillers(string? on) => SetKind(CutKind.Filler, on == "true");

    [RelayCommand]
    private void SelectBreaths(string? on) => SetKind(CutKind.Breath, on == "true");

    /// <summary>Repeats go with the fillers: both are found by Whisper.</summary>
    private void SetKind(CutKind kind, bool enabled)
    {
        static CutKind Group(CutKind k) => k == CutKind.Repeat ? CutKind.Filler : k;
        _bulkChange = true;
        foreach (var cut in Cuts.Where(c => Group(c.Region.Kind) == Group(kind))) cut.IsEnabled = enabled;
        _bulkChange = false;
        CutsChanged();
    }

    /// <summary>A box was ticked or cleared: update the time saved.</summary>
    internal void CutsChanged()
    {
        if (_bulkChange) return;
        InvalidateWaveform();
        ExportCommand.NotifyCanExecuteChanged();
        if (AnalyzedPath is null)
        {
            SummaryText = null;
            return;
        }

        var picked = Regions();
        var removed = CutList.TotalRemoved(picked, _length, EditExporter.DefaultCrossfade);
        SummaryText = Loc.F("Edit_Summary", picked.Count, Cuts.Count, FormatTime(removed), FormatTime(_length), FormatTime(_length - removed));
    }

    /// <summary>Drops fillers already inside a repeat cut and Whisper hallucinations inside a silence cut.</summary>
    internal static List<CutRegion> Deduplicate(IReadOnlyList<CutRegion> regions) => CutAnalyzer.Deduplicate(regions);

    /// <summary>The ticked regions as the export takes them; breaths turned down or cut as picked.</summary>
    private List<CutRegion> Regions() => Cuts
        .Where(c => c.IsEnabled)
        .Select(c => ForExport(c.Region with { Enabled = true }))
        .Where(r => r.Enabled)
        .ToList();

    private CutRegion ForExport(CutRegion region) =>
        region.Kind == CutKind.Breath ? CutAnalyzer.ApplyBreath(region, Breaths, BreathReduceDb) : region;
}
