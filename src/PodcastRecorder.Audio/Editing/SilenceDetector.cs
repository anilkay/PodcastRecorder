using System.Globalization;
using NAudio.Wave;
using PodcastRecorder.Audio.Denoising;
using PodcastRecorder.Audio.Sources;

namespace PodcastRecorder.Audio.Editing;

public sealed class SilenceOptions
{
    /// <summary>Windows quieter than this RMS level, in dBFS, count as silence.</summary>
    public double ThresholdDb { get; init; } = -40;

    /// <summary>Only pauses at least this long are shortened.</summary>
    public TimeSpan MinimumSilence { get; init; } = TimeSpan.FromSeconds(0.8);

    /// <summary>How much of each pause stays, half on each side, so speech keeps its rhythm.</summary>
    public TimeSpan KeptGap { get; init; } = TimeSpan.FromSeconds(0.3);

    /// <summary>The level is measured over windows this long.</summary>
    public TimeSpan Window { get; init; } = TimeSpan.FromMilliseconds(20);
}

/// <summary>The length of a recording and the pauses found in it.</summary>
public sealed record SilenceFile(TimeSpan Length, IReadOnlyList<CutRegion> Regions);

/// <summary>Finds long pauses in a recording by its RMS level in short windows.</summary>
public static class SilenceDetector
{
    internal readonly record struct QuietRun(TimeRange Range, double LevelDb, float[] WindowDb);

    /// <summary>Reads the whole file on the calling thread; call it from a background task.</summary>
    public static IReadOnlyList<CutRegion> DetectFile(
        string path, SilenceOptions options, IProgress<double>? progress = null,
        CancellationToken cancellationToken = default, bool reduceNoise = false) =>
        DetectFileWithLength(path, options, progress, cancellationToken, reduceNoise).Regions;

    /// <summary>
    /// Reads the whole file once and returns its length with the pauses found, so callers that
    /// need both (the cut analyser) do not open and decode the recording twice.
    /// </summary>
    public static SilenceFile DetectFileWithLength(
        string path, SilenceOptions options, IProgress<double>? progress = null,
        CancellationToken cancellationToken = default, bool reduceNoise = false)
    {
        using var reader = AudioFiles.Open(path);
        var source = reduceNoise ? FormatConversion.ToMixFormat(reader.ToSampleProvider()) : reader.ToSampleProvider();
        using var denoised = reduceNoise ? new DenoisedFile(source) : null;
        var length = reader.TotalTime;
        var regions = Detect((ISampleProvider?)denoised ?? source, options, length, progress, cancellationToken);
        return new SilenceFile(length, regions);
    }

    /// <summary>
    /// The part of each pause longer than <see cref="SilenceOptions.MinimumSilence"/> that goes,
    /// leaving <see cref="SilenceOptions.KeptGap"/> of it in place, keeping cut edges clear of
    /// fading word tails and pre-speech breaths inside the pause.
    /// </summary>
    /// <param name="length">Only for progress; the source is read to its end.</param>
    public static IReadOnlyList<CutRegion> Detect(
        ISampleProvider source, SilenceOptions options, TimeSpan length = default,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var regions = new List<CutRegion>();
        var halfGap = options.KeptGap / 2;
        int halfGapWindows = (int)Math.Round(halfGap / options.Window);
        var minCut = TimeSpan.FromMilliseconds(Math.Min(150, Math.Max(40, (options.MinimumSilence - options.KeptGap).TotalMilliseconds)));
        foreach (var run in FindQuiet(source, options.ThresholdDb, options.Window, length, progress, cancellationToken))
        {
            if (!TryGetCut(run, options, halfGap, halfGapWindows, minCut, out var cutStart, out var cutEnd)) continue;
            var label = string.Create(CultureInfo.InvariantCulture, $"{run.LevelDb:0} dB");
            regions.Add(new CutRegion(cutStart, cutEnd, CutKind.Silence, label));
        }

        return regions;
    }

    private static bool TryGetCut(QuietRun run, SilenceOptions options, TimeSpan halfGap, int halfGapWindows,
        TimeSpan minCut, out TimeSpan cutStart, out TimeSpan cutEnd)
    {
        var quiet = run.Range;
        cutStart = quiet.Start + halfGap;
        cutEnd = quiet.End - halfGap;
        if (quiet.Duration < options.MinimumSilence || quiet.Duration <= options.KeptGap) return false;

        if (run.WindowDb.Length > halfGapWindows * 2)
        {
            bool moved = AdjustEdges(run, options, halfGapWindows, ref cutStart, ref cutEnd);
            if (moved && cutEnd - cutStart < minCut) return false;
        }

        return cutEnd > cutStart;
    }

    private static bool AdjustEdges(QuietRun run, SilenceOptions options, int halfGapWindows,
        ref TimeSpan cutStart, ref TimeSpan cutEnd)
    {
        var quiet = run.Range;
        int count = run.WindowDb.Length;
        var sorted = run.WindowDb.OrderBy(d => d).ToArray();
        double pauseFloor = sorted[sorted.Length / 4];
        double quietCeiling = Math.Min(options.ThresholdDb, pauseFloor + 6.0);
        int startIdx = FindStartIndex(run.WindowDb, quietCeiling, halfGapWindows);
        int endIdx = FindEndIndex(run.WindowDb, quietCeiling, halfGapWindows, startIdx);
        bool moved = startIdx > halfGapWindows || endIdx < count - halfGapWindows;
        if (startIdx > halfGapWindows)
        {
            var adjustedStart = quiet.Start + options.Window * startIdx;
            if (adjustedStart > cutStart) cutStart = adjustedStart;
        }

        if (endIdx < count - halfGapWindows)
        {
            var adjustedEnd = quiet.Start + options.Window * endIdx;
            if (adjustedEnd < cutEnd) cutEnd = adjustedEnd;
        }

        return moved;
    }

    private static int FindStartIndex(float[] db, double quietCeiling, int halfGapWindows)
    {
        int endIdx = db.Length - halfGapWindows;
        int startIdx = halfGapWindows;
        while (startIdx < endIdx && (db[startIdx] > quietCeiling || (startIdx > 0 && db[startIdx - 1] > quietCeiling))) startIdx++;
        return startIdx;
    }

    private static int FindEndIndex(float[] db, double quietCeiling, int halfGapWindows, int startIdx)
    {
        int count = db.Length;
        int endIdx = count - halfGapWindows;
        while (endIdx > startIdx && (db[endIdx - 1] > quietCeiling || (endIdx < count && db[endIdx] > quietCeiling))) endIdx--;
        return endIdx;
    }

    /// <summary>Every run of windows below <paramref name="thresholdDb"/>, with its average and per-window levels.</summary>
    internal static List<QuietRun> FindQuiet(
        ISampleProvider source, double thresholdDb, TimeSpan window, TimeSpan length,
        IProgress<double>? progress, CancellationToken cancellationToken) =>
        new QuietScanner(source, thresholdDb, window, length, progress, cancellationToken).Run();

    private sealed class QuietScanner
    {
        private readonly ISampleProvider _source;
        private readonly double _threshold;
        private readonly int _rate;
        private readonly int _channels;
        private readonly int _windowFrames;
        private readonly double _totalFrames;
        private readonly IProgress<double>? _progress;
        private readonly CancellationToken _cancellationToken;
        private readonly List<QuietRun> _runs = [];
        private readonly List<float> _runWindows = [];
        private readonly float[] _buffer;
        private long _frame;
        private long _runStart = -1;
        private double _runEnergy;
        private long _runFrames;
        private double _sum;
        private int _inWindow;
        private int _blocks;

        public QuietScanner(ISampleProvider source, double thresholdDb, TimeSpan window, TimeSpan length,
            IProgress<double>? progress, CancellationToken cancellationToken)
        {
            _source = source;
            _threshold = Math.Pow(10, thresholdDb / 10); // mean square, so RMS in dB = 10·log10
            _rate = source.WaveFormat.SampleRate;
            _channels = source.WaveFormat.Channels;
            _windowFrames = Math.Max(1, (int)Math.Round(window.TotalSeconds * _rate));
            _totalFrames = Math.Max(1, length.TotalSeconds * _rate);
            _progress = progress;
            _cancellationToken = cancellationToken;
            _buffer = new float[_windowFrames * _channels * 50];
        }

        public List<QuietRun> Run()
        {
            int read;
            while ((read = _source.Read(_buffer, 0, _buffer.Length)) > 0)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                ProcessFrames(read);
                if (++_blocks % 50 == 0) _progress?.Report(Math.Min(_frame / _totalFrames, 1));
            }

            if (_inWindow > 0) EndWindow(_frame);
            EndRun(_frame);
            _progress?.Report(1);
            return _runs;
        }

        private void ProcessFrames(int read)
        {
            int frames = read / _channels;
            for (int f = 0; f < frames; f++)
            {
                for (int c = 0; c < _channels; c++)
                {
                    float s = _buffer[f * _channels + c];
                    _sum += s * s;
                }

                _frame++;
                if (++_inWindow == _windowFrames) EndWindow(_frame);
            }
        }

        private void EndWindow(long end)
        {
            double meanSquare = _sum / (_inWindow * _channels);
            if (meanSquare < _threshold)
            {
                if (_runStart < 0) _runStart = end - _inWindow;
                _runEnergy += _sum;
                _runFrames += _inWindow;
                double windowDb = meanSquare > 1e-12 ? 10 * Math.Log10(meanSquare) : -120;
                _runWindows.Add((float)Math.Max(windowDb, -120));
            }
            else
            {
                EndRun(end - _inWindow);
            }

            _sum = 0;
            _inWindow = 0;
        }

        private void EndRun(long end)
        {
            if (_runStart < 0) return;
            double level = _runEnergy > 0 ? 10 * Math.Log10(_runEnergy / (_runFrames * _channels)) : -120;
            _runs.Add(new QuietRun(new TimeRange(Time(_runStart, _rate), Time(end, _rate)), Math.Max(level, -120), [.. _runWindows]));
            _runStart = -1;
            _runEnergy = 0;
            _runFrames = 0;
            _runWindows.Clear();
        }

        private static TimeSpan Time(long frame, int rate) => TimeSpan.FromSeconds((double)frame / rate);
    }
}
