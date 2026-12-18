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
    internal readonly record struct Frame(double Db, double HighShare, double Periodic);

    internal static List<Frame> Measure(ISampleProvider source, TimeSpan length, IProgress<double>? progress, CancellationToken cancellationToken) =>
        new FrameMeter(source, length).Run(progress, cancellationToken);

    private sealed class FrameMeter
    {
        private readonly ISampleProvider _source;
        private readonly int _channels;
        private readonly int _factor;
        private readonly int _hop;
        private readonly int _window;
        private readonly int _minLag;
        private readonly int _maxLag;
        private readonly int _need;
        private readonly int _fullPerFrame;
        private readonly double _totalFrames;
        private readonly List<(double Energy, double Diff)> _levels = [];
        private readonly List<Frame> _result = [];
        private readonly List<float> _low;
        private readonly float[] _buffer;
        private long _lowBase;
        private double _energy;
        private double _diff;
        private double _previous;
        private double _box;
        private int _inFrame;
        private int _inBox;

        public FrameMeter(ISampleProvider source, TimeSpan length)
        {
            _source = source;
            int rate = source.WaveFormat.SampleRate;
            _channels = source.WaveFormat.Channels;
            _factor = Math.Max(1, rate / TargetRate);
            int lowRate = rate / _factor;
            _hop = Math.Max(1, (int)Math.Round(lowRate * Window.TotalSeconds));
            _window = _hop * 2;
            _minLag = Math.Max(1, (int)(lowRate / HighestPitch));
            _maxLag = (int)Math.Ceiling(lowRate / LowestPitch);
            _need = _window + _maxLag;
            _fullPerFrame = _hop * _factor;
            _totalFrames = Math.Max(1, length.TotalSeconds * rate);
            _low = new List<float>(_need * 4);
            _buffer = new float[8192 * _channels];
        }

        public List<Frame> Run(IProgress<double>? progress, CancellationToken cancellationToken)
        {
            long read = 0;
            int blocks = 0;
            int n;
            while ((n = _source.Read(_buffer, 0, _buffer.Length)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                int count = n / _channels;
                ProcessBlock(count);
                read += count;
                Analyse(final: false);
                if (++blocks % 20 == 0) progress?.Report(Math.Min(read / _totalFrames, 1));
            }

            Analyse(final: true);
            progress?.Report(1);
            return _result;
        }

        private void ProcessBlock(int count)
        {
            for (int f = 0; f < count; f++)
            {
                double mono = 0;
                for (int c = 0; c < _channels; c++) mono += _buffer[f * _channels + c];
                mono /= _channels;

                _energy += mono * mono;
                double step = mono - _previous;
                _diff += step * step;
                _previous = mono;
                _box += mono;
                if (++_inBox == _factor)
                {
                    _low.Add((float)(_box / _factor));
                    _box = 0;
                    _inBox = 0;
                }

                if (++_inFrame == _fullPerFrame)
                {
                    _levels.Add((_energy, _diff));
                    _energy = _diff = 0;
                    _inFrame = 0;
                }
            }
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

        private void Analyse(bool final)
        {
            // Frame i's pitch window starts at low sample i·hop.
            while (_result.Count < _levels.Count)
            {
                long start = (long)_result.Count * _hop;
                int at = (int)(start - _lowBase);
                if (!final && at + _need > _low.Count) break;
                var (e, d) = _levels[_result.Count];
                double meanSquare = e / _fullPerFrame;
                double db = meanSquare > 0 ? Math.Max(-120, 10 * Math.Log10(meanSquare)) : -120;
                double high = e > 0 ? d / e : 0;
                double periodicity = db > -80 ? Periodicity(_low, at, _window, _minLag, _maxLag) : 0;
                _result.Add(new Frame(db, high, periodicity));
            }

            // Keep only what later frames still need.
            long keepFrom = (long)_result.Count * _hop;
            int drop = (int)Math.Min(_low.Count, keepFrom - _lowBase);
            if (drop > _need * 8)
            {
                _low.RemoveRange(0, drop);
                _lowBase += drop;
            }
        }
    }

    internal static IReadOnlyList<CutRegion> Find(IReadOnlyList<Frame> frames, TimeSpan window, IReadOnlyList<TimeRange>? words)
    {
        if (frames.Count == 0) return [];
        var context = FindContext.Create(frames, window, words);
        if (context is null) return [];

        var found = new List<CutRegion>();
        int i = 0;
        while (i < frames.Count)
        {
            if (!context.IsBreath(frames[i]))
            {
                i++;
                continue;
            }

            int start = i;
            int end = BreathEnd(frames, i, context);
            i = end;
            ExpandStartEdge(frames, ref start, context);
            ExpandEndEdge(frames, ref end, context);
            int length = end - start;
            if (length < context.MinFrames || length > context.MaxFrames) continue;
            if (IsConsonant(frames, start, end, context, window)) continue;

            var from = window * start;
            var to = window * end;
            if (context.SortedWords.Any(w => Overlap(from, to, w.Start, w.End) > (to - from) / 2)) continue;
            found.Add(CreateRegion(frames, start, end, context, window, from, to));
        }

        return found;
    }

    private sealed class FindContext
    {
        public double Room { get; }

        public int MinFrames { get; }

        public int MaxFrames { get; }

        public TimeRange[] SortedWords { get; }

        private readonly double _speech;
        private readonly double _loudest;
        private readonly double _quietest;

        private FindContext(double speech, double room, TimeSpan window, TimeRange[] sortedWords)
        {
            _speech = speech;
            Room = room;
            _loudest = speech - BelowSpeechMin;
            _quietest = Math.Max(speech - BelowSpeechMax, room + AboveRoom);
            MinFrames = (int)Math.Ceiling(MinimumLength / window);
            MaxFrames = (int)(MaximumLength / window);
            SortedWords = sortedWords;
        }

        public static FindContext? Create(IReadOnlyList<Frame> frames, TimeSpan window, IReadOnlyList<TimeRange>? words)
        {
            var voicedLevels = frames.Where(f => f.Periodic >= VoicedPeriodicity && f.Db > -70).Select(f => f.Db).Order().ToList();
            // No speech to compare with: nothing can be told apart as a breath.
            if (voicedLevels.Count < 10) return null;
            double speech = voicedLevels[voicedLevels.Count / 2];
            // The room: the quiet end of what is not speech (with few pauses the 10th percentile of
            // everything would still be speech).
            var unvoiced = frames.Where(f => f.Periodic < VoicedPeriodicity).Select(f => f.Db).Order().ToList();
            double room = unvoiced.Count > 0 ? unvoiced[unvoiced.Count / 10] : -120;
            if (speech - room < BelowSpeechMin + AboveRoom) return null;
            var sortedWords = words is { Count: > 0 } ? words.Where(w => w.End > w.Start).OrderBy(w => w.Start).ToArray() : [];
            return new FindContext(speech, room, window, sortedWords);
        }

        public bool IsBreath(Frame f) => f.Db >= _quietest && f.Db <= _loudest && f.Periodic < BreathPeriodicity && f.HighShare >= BreathHighShare;

        public bool IsVoiced(Frame f) => f.Periodic >= VoicedPeriodicity && f.Db > _speech - 20;

        public bool IsQuiet(Frame f) => f.Db < Room + AboveRoom;
    }

    private static int BreathEnd(IReadOnlyList<Frame> frames, int i, FindContext context)
    {
        // A run of breath windows, letting through gaps of up to two windows.
        int end = i + 1;
        int gap = 0;
        for (int j = i + 1; j < frames.Count; j++)
        {
            if (context.IsBreath(frames[j]))
            {
                end = j + 1;
                gap = 0;
            }
            else if (++gap > 2 || context.IsVoiced(frames[j]))
            {
                break;
            }
        }

        return end;
    }

    private static void ExpandStartEdge(IReadOnlyList<Frame> frames, ref int start, FindContext context)
    {
        // Its faint edges, while they stay unpitched and above the room.
        int edge = 0;
        while (start > 0 && edge++ < 5 && frames[start - 1].Db > context.Room + 3 && frames[start - 1].Periodic < BreathPeriodicity) start--;
    }

    private static void ExpandEndEdge(IReadOnlyList<Frame> frames, ref int end, FindContext context)
    {
        int edge = 0;
        while (end < frames.Count && edge++ < 5 && frames[end].Db > context.Room + 3 && frames[end].Periodic < BreathPeriodicity) end++;
    }

    private static bool IsConsonant(IReadOnlyList<Frame> frames, int start, int end, FindContext context, TimeSpan window)
    {
        // Short and with speech right against both sides: a consonant inside a word.
        bool voicedBefore = Enumerable.Range(Math.Max(0, start - 2), Math.Min(2, start)).Any(k => context.IsVoiced(frames[k]));
        bool voicedAfter = Enumerable.Range(end, Math.Min(2, frames.Count - end)).Any(k => context.IsVoiced(frames[k]));
        return voicedBefore && voicedAfter && window * (end - start) < LongestConsonant;
    }

    private static CutRegion CreateRegion(IReadOnlyList<Frame> frames, int start, int end, FindContext context,
        TimeSpan window, TimeSpan from, TimeSpan to)
    {
        int length = end - start;
        var run = frames.Skip(start).Take(length).ToList();
        double energy = run.Average(f => Math.Pow(10, f.Db / 10));
        double level = 10 * Math.Log10(energy);
        double confidence = Math.Clamp(1 - run.Average(f => f.Periodic), 0, 1);

        // Cut out, it would join the words around it without a pause if there is little quiet on either side.
        int quietBefore = 0, quietAfter = 0;
        for (int k = start - 1; k >= 0 && context.IsQuiet(frames[k]) && quietBefore * window < CutRefiner.MinimumPause; k--) quietBefore++;
        for (int k = end; k < frames.Count && context.IsQuiet(frames[k]) && quietAfter * window < CutRefiner.MinimumPause; k++) quietAfter++;
        var left = window * (quietBefore + quietAfter);
        var pause = left < CutRefiner.MinimumPause ? Min(CutRefiner.AddedPause - left, to - from) : TimeSpan.Zero;
        return new CutRegion(from, to, CutKind.Breath,
            string.Create(CultureInfo.InvariantCulture, $"{level:0} dB"), confidence, Pause: pause);
    }

    private static TimeSpan Overlap(TimeSpan aStart, TimeSpan aEnd, TimeSpan bStart, TimeSpan bEnd)
    {
        var start = aStart > bStart ? aStart : bStart;
        var end = aEnd < bEnd ? aEnd : bEnd;
        return end > start ? end - start : TimeSpan.Zero;
    }

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;
}
