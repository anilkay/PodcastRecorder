using PodcastRecorder.Audio.Editing;
using PodcastRecorder.Audio.Sources;
using PodcastRecorder.Speech.Fillers;

namespace PodcastRecorder.Speech.Editing;

public enum CutAnalysisStage
{
    Silences,
    Speech,
    Breaths,
}

public sealed record CutAnalysisProgress(CutAnalysisStage Stage, double Fraction, string? SpeechStage = null);

public sealed record CutAnalysisOptions
{
    public required SilenceOptions Silence { get; init; }

    public bool DetectFillers { get; init; }

    public bool DetectRepeats { get; init; }

    public bool DetectBreaths { get; init; }

    public bool ReduceNoise { get; init; }

    public IReadOnlyList<string> FillerWords { get; init; } = [];

    public string WhisperModelFolder { get; init; } = "";

    public string WhisperModel { get; init; } = "";

    public string? Language { get; init; }

    /// <summary>When Whisper fails, keep the silences instead of failing (the automatic edit).</summary>
    public bool SilencesIfWhisperFails { get; init; }
}

public sealed record CutAnalysisResult(TimeSpan Length, IReadOnlyList<CutRegion> Regions, string? WhisperProblem);

public static class CutAnalyzer
{
    public static async Task<CutAnalysisResult> AnalyzeAsync(string path, CutAnalysisOptions options,
        IProgress<CutAnalysisProgress>? progress = null, CancellationToken cancellationToken = default)
    {
        // Fillers and repeats both come out of the same Whisper pass.
        bool fillers = options.DetectFillers || options.DetectRepeats;
        // Silence detection is quick; most of the time goes to Whisper.
        double silenceShare = fillers ? 0.1 : 1;
        var silenceProgress = progress is null ? null : new Relay<double>(p =>
            progress.Report(new CutAnalysisProgress(CutAnalysisStage.Silences, p * silenceShare)));
        string? whisperProblem = null;

        var (length, silences) = await Task.Run(() =>
        {
            TimeSpan total;
            using (var reader = AudioFiles.Open(path)) total = reader.TotalTime;
            return (total, SilenceDetector.DetectFile(path, options.Silence, silenceProgress, cancellationToken, options.ReduceNoise));
        }, cancellationToken);
        var found = silences.ToList();
        IReadOnlyList<TimeRange>? words = null;

        if (fillers)
        {
            (found, words, whisperProblem) = await AnalyzeSpeechAsync(path, found, options, progress, silenceShare, cancellationToken);
        }

        if (options.DetectBreaths)
        {
            found.AddRange(await DetectBreathsAsync(path, words, found, options, progress, cancellationToken));
        }

        return new CutAnalysisResult(length, found.OrderBy(r => r.Start).ToList(), whisperProblem);
    }

    private static async Task<(List<CutRegion> Found, IReadOnlyList<TimeRange>? Words, string? WhisperProblem)> AnalyzeSpeechAsync(
        string path, List<CutRegion> found, CutAnalysisOptions options, IProgress<CutAnalysisProgress>? progress,
        double silenceShare, CancellationToken cancellationToken)
    {
        var fillerList = FillerMatcher.ParseList(options.FillerWords);
        var fillerProgress = progress is null ? null : new Relay<TranscriptionProgress>(p =>
            progress.Report(new CutAnalysisProgress(CutAnalysisStage.Speech,
                silenceShare + p.Fraction * (1 - silenceShare), p.Stage)));
        var model = options.WhisperModel;
        var language = string.IsNullOrWhiteSpace(options.Language) ? null : options.Language.Trim();
        string? whisperProblem = null;
        IReadOnlyList<TimeRange>? words = null;
        try
        {
            using var detector = new FillerDetector(options.WhisperModelFolder, model);
            var result = await Task.Run(() => detector.DetectFileAsync(path, fillerList, language, progress: fillerProgress, cancellationToken: cancellationToken), cancellationToken);
            if (options.DetectFillers) found.AddRange(result.Fillers);
            if (options.DetectRepeats) found.AddRange(RepeatMatcher.Match(result.Words, fillerList));
            words = result.Words
                .Where(w => w.End > w.Start && w.Text.Any(char.IsLetterOrDigit))
                .Select(w => new TimeRange(w.Start, w.End))
                .ToList();
        }
        catch (Exception ex) when (options.SilencesIfWhisperFails && ex is not OperationCanceledException)
        {
            whisperProblem = ex.Message;
        }

        // Whisper's word times are rough: the cut edges are moved onto the audio itself.
        found = [.. await Task.Run(() => CutRefiner.RefineFile(path, found, options.Silence.KeptGap, words, cancellationToken, options.ReduceNoise), cancellationToken)];
        return (Deduplicate(found), words, whisperProblem);
    }

    private static async Task<IReadOnlyList<CutRegion>> DetectBreathsAsync(
        string path, IReadOnlyList<TimeRange>? words, IReadOnlyList<CutRegion> others, CutAnalysisOptions options,
        IProgress<CutAnalysisProgress>? progress, CancellationToken cancellationToken)
    {
        progress?.Report(new CutAnalysisProgress(CutAnalysisStage.Breaths, 0));
        var breathProgress = progress is null ? null : new Relay<double>(p =>
            progress.Report(new CutAnalysisProgress(CutAnalysisStage.Breaths, p)));
        return await Task.Run(() => BreathDetector.WithoutOverlaps(
            BreathDetector.DetectFile(path, words, breathProgress, cancellationToken, options.ReduceNoise), others), cancellationToken);
    }

    /// <summary>Drops fillers already inside a repeat cut and Whisper hallucinations inside a silence cut.</summary>
    internal static List<CutRegion> Deduplicate(IReadOnlyList<CutRegion> regions)
    {
        var silences = regions.Where(r => r.Kind == CutKind.Silence).ToList();
        var activeRepeats = regions
            .Where(r => r.Kind == CutKind.Repeat && !silences.Any(s => r.Start >= s.Start && r.End <= s.End))
            .ToList();
        var result = new List<CutRegion>(regions.Count);
        foreach (var r in regions)
        {
            if (r.Kind is CutKind.Filler or CutKind.Repeat && silences.Any(s => r.Start >= s.Start && r.End <= s.End))
            {
                continue;
            }

            if (r.Kind == CutKind.Filler && r.Duration > TimeSpan.Zero
                && activeRepeats.Any(rep => Overlap(r.Start, r.End, rep.Start, rep.End) > r.Duration / 2))
            {
                continue;
            }

            result.Add(r);
        }

        return result;
    }

    internal static TimeSpan Overlap(TimeSpan aStart, TimeSpan aEnd, TimeSpan bStart, TimeSpan bEnd)
    {
        var start = aStart > bStart ? aStart : bStart;
        var end = aEnd < bEnd ? aEnd : bEnd;
        return end > start ? end - start : TimeSpan.Zero;
    }

    /// <summary>
    /// Passes each report straight on. <see cref="Progress{T}"/> would post it to the UI thread a
    /// second time (the caller's progress posts too), so a last report could land after the result.
    /// </summary>
    private sealed class Relay<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    internal static CutRegion ApplyBreath(CutRegion region, BreathAction action, double reduceDb) =>
        BreathDetector.Apply(region, action, reduceDb);
}
