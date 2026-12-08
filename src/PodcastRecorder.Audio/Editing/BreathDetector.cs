using System.Globalization;
using System.Runtime.InteropServices;
using NAudio.Wave;
using PodcastRecorder.Audio.Denoising;
using PodcastRecorder.Audio.Sources;

namespace PodcastRecorder.Audio.Editing;

/// <summary>What happens to the breaths found between words.</summary>
public enum BreathAction
{
    /// <summary>Breaths are not looked for.</summary>
    Off,

    /// <summary>Breaths stay but are turned down, so the speech still sounds like a person talking.</summary>
    Reduce,

    /// <summary>Breaths are cut out, with room tone left in their place if no pause would be left.</summary>
    Cut,
}

/// <summary>
/// Finds breaths between words. In 10 ms windows it measures the level, how much of the sound is
/// high frequency, and how periodic it is (voiced speech has a pitch; a breath is noise). A breath is
/// a run of unpitched, noisy windows a good deal quieter than the speech and louder than the room,
/// 0.12 to 1.2 s long, that is not inside a word: a short run with speech right on both sides is a
/// consonant ("s", "ş", "f"), and with a transcript a run that a word covers is left alone too.
/// </summary>
public static class BreathDetector
{
    /// <summary>The level is measured over windows this long.</summary>
    public static TimeSpan Window { get; } = TimeSpan.FromMilliseconds(10);

    /// <summary>How far a breath is turned down by default.</summary>
    public const double DefaultReduceDb = -15;

    public static TimeSpan MinimumLength { get; } = TimeSpan.FromMilliseconds(120);

    public static TimeSpan MaximumLength { get; } = TimeSpan.FromMilliseconds(1200);

    /// <summary>A noisy run between two voiced sounds that is shorter than this is taken for a consonant.</summary>
    internal static TimeSpan LongestConsonant { get; } = TimeSpan.FromMilliseconds(250);

    /// <summary>A breath must be at least this much quieter than the speech, in dB.</summary>
    internal const double BelowSpeechMin = 8;

    /// <summary>Quieter than this under the speech, in dB, it is not worth touching.</summary>
    internal const double BelowSpeechMax = 45;

    /// <summary>A breath must be at least this much louder than the room, in dB.</summary>
    internal const double AboveRoom = 6;

    /// <summary>Windows more periodic than this have a pitch: voiced speech, not breath.</summary>
    internal const double VoicedPeriodicity = 0.6;

    /// <summary>Breath windows are less periodic than this.</summary>
    internal const double BreathPeriodicity = 0.45;

    /// <summary>Breath windows have at least this share of high frequency energy (see <see cref="Frame.HighShare"/>).</summary>
    internal const double BreathHighShare = 0.02;

    private const int TargetRate = 8000;
    private const double LowestPitch = 70;
    private const double HighestPitch = 400;

    /// <summary>Reads the whole file on the calling thread; call it from a background task.</summary>
    /// <param name="words">Transcribed words, if there are any: a breath is never looked for inside one.</param>
    public static IReadOnlyList<CutRegion> DetectFile(
        string path, IReadOnlyList<TimeRange>? words = null, IProgress<double>? progress = null,
        CancellationToken cancellationToken = default, bool reduceNoise = false)
    {
        using var reader = AudioFiles.Open(path);
        var source = FormatConversion.ToMixFormat(reader.ToSampleProvider());
        using var denoised = reduceNoise ? new DenoisedFile(source) : null;
        return Detect((ISampleProvider?)denoised ?? source, words, reader.TotalTime, progress, cancellationToken);
    }

    /// <summary>
    /// Every breath found, as a <see cref="CutKind.Breath"/> region with <see cref="CutRegion.Pause"/>
    /// set to what it would need if it were cut; <see cref="Apply"/> turns it into a reduction or a cut.
    /// </summary>
    public static IReadOnlyList<CutRegion> Detect(
        ISampleProvider source, IReadOnlyList<TimeRange>? words = null, TimeSpan length = default,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var frames = Measure(source, length, progress, cancellationToken);
        return Find(frames, Window, words);
    }

    /// <summary>A breath as the export should treat it: turned down by <paramref name="reduceDb"/>, or cut.</summary>
    public static CutRegion Apply(CutRegion breath, BreathAction action, double reduceDb = DefaultReduceDb) => action switch
    {
        BreathAction.Reduce => breath with { GainDb = Math.Min(-1, reduceDb) },
        BreathAction.Cut => breath with { GainDb = 0 },
        _ => breath with { Enabled = false },
    };

    /// <summary>Breaths that a cut found otherwise (a silence, a filler) already mostly covers are dropped.</summary>
    public static IReadOnlyList<CutRegion> WithoutOverlaps(IEnumerable<CutRegion> breaths, IReadOnlyCollection<CutRegion> others) =>
        breaths.Where(b => !others.Any(o => Overlap(b.Start, b.End, o.Start, o.End) > b.Duration / 2)).ToList();

    /// <summary>One 10 ms window: its level in dBFS, the share of high frequencies and how periodic it is (0..1).</summary>
    internal readonly record struct Frame(double Db, double HighShare, double Periodicity);

    internal static List<Frame> Measure(ISampleProvider source, TimeSpan length, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        int rate = source.WaveFormat.SampleRate;
        int channels = source.WaveFormat.Channels;
        int factor = Math.Max(1, rate / TargetRate);
        int lowRate = rate / factor;
        int hop = Math.Max(1, (int)Math.Round(lowRate * Window.TotalSeconds));
        int window = hop * 2;
        int minLag = Math.Max(1, (int)(lowRate / HighestPitch));
        int maxLag = (int)Math.Ceiling(lowRate / LowestPitch);
        int need = window + maxLag;
        int fullPerFrame = hop * factor;
        double totalFrames = Math.Max(1, length.TotalSeconds * rate);

        var levels = new List<(double Energy, double Diff)>();
        var result = new List<Frame>();
        var low = new List<float>(need * 4);
        long lowBase = 0;

        double energy = 0, diff = 0, previous = 0, box = 0;
        int inFrame = 0, inBox = 0;
        long read = 0;
        var buffer = new float[8192 * channels];
        int n;
        int blocks = 0;

        void Analyse(bool final)
        {
            // Frame i's pitch window starts at low sample i·hop.
            while (result.Count < levels.Count)
            {
                long start = (long)result.Count * hop;
                int at = (int)(start - lowBase);
                if (!final && at + need > low.Count) break;
                var (e, d) = levels[result.Count];
                double meanSquare = e / fullPerFrame;
                double db = meanSquare > 0 ? Math.Max(-120, 10 * Math.Log10(meanSquare)) : -120;
                double high = e > 0 ? d / e : 0;
                double periodicity = db > -80 ? Periodicity(low, at, window, minLag, maxLag) : 0;
                result.Add(new Frame(db, high, periodicity));
            }

            // Keep only what later frames still need.
            long keepFrom = (long)result.Count * hop;
            int drop = (int)Math.Min(low.Count, keepFrom - lowBase);
            if (drop > need * 8)
            {
                low.RemoveRange(0, drop);
                lowBase += drop;
            }
        }

        while ((n = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = n / channels;
            for (int f = 0; f < count; f++)
            {
                double mono = 0;
                for (int c = 0; c < channels; c++) mono += buffer[f * channels + c];
                mono /= channels;

                energy += mono * mono;
                double step = mono - previous;
                diff += step * step;
                previous = mono;
                box += mono;
                if (++inBox == factor)
                {
                    low.Add((float)(box / factor));
                    box = 0;
                    inBox = 0;
                }

                if (++inFrame == fullPerFrame)
                {
                    levels.Add((energy, diff));
                    energy = diff = 0;
                    inFrame = 0;
                }
            }

            read += count;
            Analyse(final: false);
            if (++blocks % 20 == 0) progress?.Report(Math.Min(read / totalFrames, 1));
        }

        Analyse(final: true);
        progress?.Report(1);
        return result;
    }

    /// <summary>The highest normalised autocorrelation over the pitch lags, 0 for noise, near 1 for a held vowel.</summary>
    private static double Periodicity(List<float> samples, int at, int window, int minLag, int maxLag)
    {
        if (at < 0) return 0;
        var x = CollectionsMarshal.AsSpan(samples);
        double best = 0;
        for (int lag = minLag; lag <= maxLag; lag++)
        {
            double xy = 0, xx = 0, yy = 0;
            int end = Math.Min(at + window, x.Length - lag);
            for (int i = at; i < end; i++)
            {
                double a = x[i], b = x[i + lag];
                xy += a * b;
                xx += a * a;
                yy += b * b;
            }

            if (xx <= 0 || yy <= 0) continue;
            double r = xy / Math.Sqrt(xx * yy);
            if (r > best) best = r;
        }

        return best;
    }

    internal static IReadOnlyList<CutRegion> Find(IReadOnlyList<Frame> frames, TimeSpan window, IReadOnlyList<TimeRange>? words)
    {
        if (frames.Count == 0) return [];

        var voicedLevels = frames.Where(f => f.Periodicity >= VoicedPeriodicity && f.Db > -70).Select(f => f.Db).Order().ToList();
        // No speech to compare with: nothing can be told apart as a breath.
        if (voicedLevels.Count < 10) return [];
        double speech = voicedLevels[voicedLevels.Count / 2];
        // The room: the quiet end of what is not speech (with few pauses the 10th percentile of
        // everything would still be speech).
        var unvoiced = frames.Where(f => f.Periodicity < VoicedPeriodicity).Select(f => f.Db).Order().ToList();
        double room = unvoiced.Count > 0 ? unvoiced[unvoiced.Count / 10] : -120;
        if (speech - room < BelowSpeechMin + AboveRoom) return [];

        double loudest = speech - BelowSpeechMin;
        double quietest = Math.Max(speech - BelowSpeechMax, room + AboveRoom);
        bool IsBreath(Frame f) => f.Db >= quietest && f.Db <= loudest && f.Periodicity < BreathPeriodicity && f.HighShare >= BreathHighShare;
        bool IsVoiced(Frame f) => f.Periodicity >= VoicedPeriodicity && f.Db > speech - 20;
        bool IsQuiet(Frame f) => f.Db < room + AboveRoom;

        int minFrames = (int)Math.Ceiling(MinimumLength / window);
        int maxFrames = (int)(MaximumLength / window);
        var sortedWords = words is { Count: > 0 } ? words.Where(w => w.End > w.Start).OrderBy(w => w.Start).ToArray() : [];

        var found = new List<CutRegion>();
        int i = 0;
        while (i < frames.Count)
        {
            if (!IsBreath(frames[i]))
            {
                i++;
                continue;
            }

            // A run of breath windows, letting through gaps of up to two windows.
            int start = i, end = i + 1, gap = 0;
            for (int j = i + 1; j < frames.Count; j++)
            {
                if (IsBreath(frames[j]))
                {
                    end = j + 1;
                    gap = 0;
                }
                else if (++gap > 2 || IsVoiced(frames[j]))
                {
                    break;
                }
            }

            i = end;
            // Its faint edges, while they stay unpitched and above the room.
            int edge = 0;
            while (start > 0 && edge++ < 5 && frames[start - 1].Db > room + 3 && frames[start - 1].Periodicity < BreathPeriodicity) start--;
            edge = 0;
            while (end < frames.Count && edge++ < 5 && frames[end].Db > room + 3 && frames[end].Periodicity < BreathPeriodicity) end++;

            int length = end - start;
            if (length < minFrames || length > maxFrames) continue;

            // Short and with speech right against both sides: a consonant inside a word.
            bool voicedBefore = Enumerable.Range(Math.Max(0, start - 2), Math.Min(2, start)).Any(k => IsVoiced(frames[k]));
            bool voicedAfter = Enumerable.Range(end, Math.Min(2, frames.Count - end)).Any(k => IsVoiced(frames[k]));
            if (voicedBefore && voicedAfter && window * length < LongestConsonant) continue;

            var from = window * start;
            var to = window * end;
            if (sortedWords.Any(w => Overlap(from, to, w.Start, w.End) > (to - from) / 2)) continue;

            var run = frames.Skip(start).Take(length).ToList();
            double energy = run.Average(f => Math.Pow(10, f.Db / 10));
            double level = 10 * Math.Log10(energy);
            double confidence = Math.Clamp(1 - run.Average(f => f.Periodicity), 0, 1);

            // Cut out, it would join the words around it without a pause if there is little quiet on either side.
            int quietBefore = 0, quietAfter = 0;
            for (int k = start - 1; k >= 0 && IsQuiet(frames[k]) && quietBefore * window < CutRefiner.MinimumPause; k--) quietBefore++;
            for (int k = end; k < frames.Count && IsQuiet(frames[k]) && quietAfter * window < CutRefiner.MinimumPause; k++) quietAfter++;
            var left = window * (quietBefore + quietAfter);
            var pause = left < CutRefiner.MinimumPause ? Min(CutRefiner.AddedPause - left, to - from) : TimeSpan.Zero;

            found.Add(new CutRegion(from, to, CutKind.Breath,
                string.Create(CultureInfo.InvariantCulture, $"{level:0} dB"), confidence, Pause: pause));
        }

        return found;
    }

    private static TimeSpan Overlap(TimeSpan aStart, TimeSpan aEnd, TimeSpan bStart, TimeSpan bEnd)
    {
        var start = aStart > bStart ? aStart : bStart;
        var end = aEnd < bEnd ? aEnd : bEnd;
        return end > start ? end - start : TimeSpan.Zero;
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;
}
