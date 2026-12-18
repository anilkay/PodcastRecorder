using NAudio.Wave;
using PodcastRecorder.Audio.Denoising;
using PodcastRecorder.Audio.Sources;

namespace PodcastRecorder.Audio.Editing;

/// <summary>
/// Moves the edges of filler and repeat cuts, which come from Whisper's word times, onto the
/// audio itself. Whisper often ends a filler too early, so its tail ("ııı-ı") stayed in, and a cut
/// that lands inside a sound is heard as a click or a chopped syllable. Here the level of the
/// recording in 10 ms windows decides: a filler's cut is stretched over all of its sound, its
/// edges are placed in the quiet on either side of it, and only as much of that quiet is kept as a
/// natural pause needs, so the splice joins room tone to room tone. Silence cuts are left alone;
/// they already sit in quiet.
/// </summary>
public static class CutRefiner
{
    /// <summary>The level is measured over windows this long.</summary>
    public static TimeSpan Window { get; } = TimeSpan.FromMilliseconds(10);

    /// <summary>How far past Whisper's end a filler's sound may still run.</summary>
    public static TimeSpan MaximumTail { get; } = TimeSpan.FromMilliseconds(450);

    /// <summary>How far before Whisper's start a cut's sound may already begin.</summary>
    public static TimeSpan MaximumLead { get; } = TimeSpan.FromMilliseconds(100);

    /// <summary>How far after Whisper's start a filler's sound may only begin.</summary>
    public static TimeSpan MaximumLate { get; } = TimeSpan.FromMilliseconds(250);

    /// <summary>How far into the quiet around a cut is looked at.</summary>
    public static TimeSpan MaximumGap { get; } = TimeSpan.FromSeconds(1);

    /// <summary>The shortest run of quiet windows that counts as a gap between sounds.</summary>
    public static TimeSpan MinimumGap { get; } = TimeSpan.FromMilliseconds(20);

    /// <summary>A cut edge stays at least this far from the sound it borders, for the crossfade.</summary>
    public static TimeSpan Margin { get; } = TimeSpan.FromMilliseconds(30);

    /// <summary>A cut that leaves less quiet than this between the words around it gets a pause added.</summary>
    public static TimeSpan MinimumPause { get; } = TimeSpan.FromMilliseconds(100);

    /// <summary>The pause made there, counting the quiet that is left (never more than the kept pause setting).</summary>
    public static TimeSpan AddedPause { get; } = TimeSpan.FromMilliseconds(180);

    /// <summary>Reads the whole file on the calling thread; call it from a background task.</summary>
    /// <param name="keptPause">How much quiet stays where a filler was, as for long pauses.</param>
    public static IReadOnlyList<CutRegion> RefineFile(
        string path, IReadOnlyList<CutRegion> regions, TimeSpan keptPause, CancellationToken cancellationToken = default) =>
        RefineFile(path, regions, keptPause, words: null, cancellationToken);

    /// <summary>Reads the whole file on the calling thread; call it from a background task.</summary>
    /// <param name="keptPause">How much quiet stays where a filler was, as for long pauses.</param>
    /// <param name="words">Transcribed spoken word ranges, used to keep cut edges clear of neighboring words.</param>
    public static IReadOnlyList<CutRegion> RefineFile(
        string path, IReadOnlyList<CutRegion> regions, TimeSpan keptPause,
        IReadOnlyList<TimeRange>? words, CancellationToken cancellationToken = default, bool reduceNoise = false)
    {
        if (!regions.Any(NeedsRefining)) return regions;
        using var reader = AudioFiles.Open(path);
        var source = reduceNoise ? FormatConversion.ToMixFormat(reader.ToSampleProvider()) : reader.ToSampleProvider();
        using var denoised = reduceNoise ? new DenoisedFile(source) : null;
        var envelope = Envelope.Measure((ISampleProvider?)denoised ?? source, Window, cancellationToken);
        return Refine(envelope, regions, keptPause, words);
    }

    public static IReadOnlyList<CutRegion> Refine(
        Envelope envelope, IReadOnlyList<CutRegion> regions, TimeSpan keptPause, IReadOnlyList<TimeRange>? words = null)
    {
        if (envelope.Count == 0) return regions;
        double quiet = envelope.QuietLevel();
        TimeRange[] sortedWords = words is { Count: > 0 }
            ? words.Where(w => w.End > w.Start).OrderBy(w => w.Start).ToArray()
            : [];
        return regions.Select(r => NeedsRefining(r) ? Refine(envelope, r, quiet, keptPause, sortedWords) : r).ToList();
    }

    private static bool NeedsRefining(CutRegion region) => region.Kind is CutKind.Filler or CutKind.Repeat;

    private static CutRegion Refine(Envelope env, CutRegion region, double quietDb, TimeSpan keptPause, TimeRange[] sortedWords) =>
        new Refiner(env, region, quietDb, keptPause, sortedWords).Compute();

    private sealed class Refiner
    {
        private static TimeSpan Midpoint(TimeRange word) => word.Start + (word.End - word.Start) / 2;

        private readonly Envelope _env;
        private readonly CutRegion _region;
        private readonly double _quietDb;
        private readonly TimeSpan _keptPause;
        private readonly int _s;
        private readonly int _e;
        private readonly int _gapWindows;
        private readonly int _minGap;
        private readonly TimeRange? _prevWord;
        private readonly TimeRange? _nextWord;
        private readonly TimeRange? _lastCutWord;

        public Refiner(Envelope env, CutRegion region, double quietDb, TimeSpan keptPause, TimeRange[] sortedWords)
        {
            _env = env;
            _region = region;
            _quietDb = quietDb;
            _keptPause = keptPause;
            _s = Math.Clamp(env.Index(region.Start), 0, env.Count - 1);
            _e = Math.Clamp(env.Index(region.End), _s + 1, env.Count);
            _gapWindows = env.Windows(MaximumGap);
            _minGap = Math.Max(1, env.Windows(MinimumGap));

            TimeRange? prev = null, next = null, lastCut = null;
            foreach (var w in sortedWords)
            {
                var mid = Midpoint(w);
                if (w.Start < region.Start && mid < region.Start)
                {
                    prev = w;
                }
                else if (w.End > region.End && mid > region.End)
                {
                    next ??= w;
                }
                else if (w.Start >= region.Start && mid <= region.End)
                {
                    lastCut = w;
                }
            }

            _prevWord = prev;
            _nextWord = next;
            _lastCutWord = lastCut;
        }

        private bool Quiet(int i) => _env.Level(i) < _quietDb;

        // The quiet run a cut edge borders, or null when the sound runs straight on.
        private (int Start, int End)? RunAround(int i)
        {
            if (i < 0 || i >= _env.Count || !Quiet(i)) return null;
            int a = i, b = i + 1;
            while (a > 0 && i - a < _gapWindows && Quiet(a - 1)) a--;
            while (b < _env.Count && b - i < _gapWindows && Quiet(b)) b++;
            return b - a >= _minGap ? (a, b) : null;
        }

        private (int Start, int End)? Search(int from, int limit, int step)
        {
            for (int i = from; step > 0 ? i < limit : i > limit; i += step)
            {
                if (i < 0 || i >= _env.Count) break;
                if (RunAround(i) is { } run) return run;
            }

            return null;
        }

        public CutRegion Compute()
        {
            // After it. Computed before `before` so Lead() cannot mistake `after` for `before`.
            // A filler's sound may run on past Whisper's end, so its gap is looked for forwards;
            // a repeat's cut ends where the second attempt starts, so it is looked for backwards.
            var after = RunAround(_e - 1) ?? RunAround(_e) ?? (_region.Kind == CutKind.Filler ? Tail() : RepeatAfter());
            var before = RunAround(_s) ?? RunAround(_s - 1) ?? Lead(after) ?? Search(_s - 1, BeforeLimit(), -1);

            // Nothing loud between the two gaps: Whisper put the cut in a pause; leave it to the user.
            if (before is { } b0 && after is { } a0 && a0.Start <= b0.End) return _region;

            int start = StartPosition(before, after);
            int end = EndPosition(before, after);
            if (end <= start) return _region;

            // Words that would end up touching get a short pause of room tone between them.
            var pause = PauseBetween(before, after, start, end);
            return _region with { Start = _env.Time(start), End = _env.Time(end), Pause = pause };
        }

        // A filler's tail fades from its own level; anything louder, or a rise after it had faded,
        // is the next word starting, which must not be swallowed on the way to the next gap.
        private (int Start, int End)? Tail()
        {
            var bounds = TailBounds();
            if (bounds.Limit <= _e) return null;
            if (Search(_e, bounds.Limit, 1) is not { } found) return null;
            double own = OwnLevel();
            if (!TailGapAllowed(found, bounds, own)) return null;
            return LevelsStayQuiet(found.Start, own) ? found : null;
        }

        private TailBound TailBounds()
        {
            int limit = _e + _env.Windows(MaximumTail);
            if (_nextWord is not { } nextWord) return new TailBound(limit, 0, 0, 0, false);
            int nextStart = _env.Index(nextWord.Start);
            int nextEnd = _env.Index(nextWord.End);
            int nextLen = Math.Max(1, nextEnd - nextStart);
            int minAfterGap = Math.Min(_env.Windows(TimeSpan.FromMilliseconds(80)), Math.Max(1, nextLen / 2));
            limit = Math.Min(limit, nextEnd - minAfterGap);
            if (nextStart > _e) limit = Math.Min(limit, nextStart + _env.Windows(TimeSpan.FromMilliseconds(50)));
            return new TailBound(limit, nextStart, nextEnd, minAfterGap, true);
        }

        private double OwnLevel()
        {
            double own = double.MinValue;
            for (int i = _s; i < _e; i++) own = Math.Max(own, _env.Level(i));
            return own;
        }

        private bool TailGapAllowed((int Start, int End) found, TailBound bounds, double own)
        {
            if (!bounds.HasNextWord) return true;
            if (found.End + bounds.MinAfterGap > bounds.NextEnd) return false;
            if (!HasSpeechAfter(found.End, bounds.NextEnd)) return false;
            if (found.Start <= bounds.NextStart + _env.Windows(TimeSpan.FromMilliseconds(50))) return true;
            bool isRealPause = found.End - found.Start >= _env.Windows(TimeSpan.FromMilliseconds(40));
            bool fadedIntoGap = _env.Level(found.Start - 1) < own - 3;
            return isRealPause || fadedIntoGap;
        }

        private bool HasSpeechAfter(int from, int nextEnd)
        {
            int speechLimit = Math.Min(nextEnd, _env.Count);
            for (int i = from; i < speechLimit; i++)
            {
                if (!Quiet(i)) return true;
            }

            return false;
        }

        private bool LevelsStayQuiet(int until, double own)
        {
            double lowest = double.MaxValue;
            for (int i = _e; i < until; i++)
            {
                // Over 30 ms, so the dips between voice pulses do not count as the sound dying down.
                double level = Math.Max(_env.Level(i - 1), Math.Max(_env.Level(i), _env.Level(i + 1)));
                if (LevelTooLoud(level, lowest, own)) return false;
                lowest = Math.Min(lowest, level);
            }

            return true;
        }

        // Louder than the filler, or rising back near its level after it had died down:
        // a new word. A quieter second pulse ("ii-ii") still belongs to the filler.
        private static bool LevelTooLoud(double level, double lowest, double own) =>
            level > own + 1 || (level > lowest + 6 && level > own - 6);

        private (int Start, int End)? RepeatAfter()
        {
            int floor = Math.Max(_s, _e - 1 - _env.Windows(MaximumLate));
            if (_lastCutWord is { } last)
            {
                int lastStart = _env.Index(last.Start);
                int lastEnd = _env.Index(last.End);
                floor = Math.Max(floor, lastStart + (lastEnd - lastStart) / 2);
            }

            return Search(_e - 1, floor - 1, -1);
        }

        // Whisper often starts a cut too early, in the tail of the word before it: the quiet
        // that really comes before the cut is then a little after the start, with the cut's
        // sound still to come.
        private (int Start, int End)? Lead((int Start, int End)? after)
        {
            int maxForward = _env.Windows(_region.Kind == CutKind.Filler ? MaximumLate : MaximumLead);
            int limit = Math.Min(_s + maxForward, _s + (_e - _s) / 2);
            if (after is { } a) limit = Math.Min(limit, a.Start);
            if (limit <= _s + 1) return null;
            if (Search(_s + 1, limit, 1) is not { } gap) return null;
            if (after is { } a2 && gap.End >= a2.Start) return null;
            int soundEnd = after is { } a3 ? Math.Min(_e, a3.Start) : _e;
            for (int i = gap.End; i < soundEnd; i++)
            {
                if (!Quiet(i)) return gap;
            }

            return null;
        }

        // Before the cut: the quiet it starts in, forward past a previous word's tail, or a little earlier.
        private int BeforeLimit()
        {
            int beforeLimit = _s - 1 - _env.Windows(MaximumLead);
            if (_prevWord is { } pw)
            {
                int prevStart = _env.Index(pw.Start);
                int prevEnd = _env.Index(pw.End);
                int prevFloor = Math.Max(prevStart + Math.Max(1, (prevEnd - prevStart) / 2), prevEnd - _env.Windows(TimeSpan.FromMilliseconds(40)));
                beforeLimit = Math.Max(beforeLimit, prevFloor - 1);
            }

            return beforeLimit;
        }

        private (int Before, int After) KeptParts((int Start, int End)? before, (int Start, int End)? after)
        {
            int keep = _env.Windows(_keptPause);
            int gb = before is { } bb ? bb.End - bb.Start : 0;
            int ga = after is { } aa ? aa.End - aa.Start : 0;
            int kept = Math.Min(gb + ga, keep);
            int kb = Math.Min(gb, kept / 2);
            int ka = Math.Min(ga, kept - kb);
            kb = Math.Min(gb, kept - ka);
            return (kb, ka);
        }

        private int StartPosition((int Start, int End)? before, (int Start, int End)? after)
        {
            var (kb, _) = KeptParts(before, after);
            if (before is { } gapBefore)
            {
                // Keep the crossfade clear of the sounds on both sides, as far as the gap allows.
                int margin = _env.Windows(Margin);
                int m = Math.Min(margin, (gapBefore.End - gapBefore.Start) / 2);
                return Math.Clamp(gapBefore.Start + kb, gapBefore.Start + m, gapBefore.End - m);
            }

            int minStart = _s - _env.Windows(TimeSpan.FromMilliseconds(40));
            if (_prevWord is { } prev)
            {
                int prevStart = _env.Index(prev.Start);
                int prevEnd = _env.Index(prev.End);
                minStart = Math.Max(minStart, Math.Max(prevStart + (prevEnd - prevStart) / 2, prevEnd - _env.Windows(TimeSpan.FromMilliseconds(20))));
            }

            int maxStart = Math.Max(minStart, Math.Min(_e - 1, _s + _env.Windows(TimeSpan.FromMilliseconds(40))));
            return _env.QuietestNear(minStart, maxStart, _s, preferLate: true);
        }

        private int EndPosition((int Start, int End)? before, (int Start, int End)? after)
        {
            var (_, ka) = KeptParts(before, after);
            if (after is { } gapAfter)
            {
                int margin = _env.Windows(Margin);
                int m = Math.Min(margin, (gapAfter.End - gapAfter.Start) / 2);
                return Math.Clamp(gapAfter.End - ka, gapAfter.Start + m, gapAfter.End - m);
            }

            // The sound runs straight into the next word: join at the quietest moment near the edge.
            int minEnd = Math.Max(_s + 1, _e - _env.Windows(TimeSpan.FromMilliseconds(40)));
            int maxEnd = _e + _env.Windows(TimeSpan.FromMilliseconds(40));
            if (_nextWord is { } next)
            {
                int nextStart = _env.Index(next.Start);
                int nextEnd = _env.Index(next.End);
                maxEnd = Math.Min(maxEnd, Math.Min(nextEnd - (nextEnd - nextStart) / 2, nextStart + _env.Windows(TimeSpan.FromMilliseconds(20))));
            }

            if (minEnd > maxEnd) minEnd = maxEnd;
            return _env.QuietestNear(minEnd, maxEnd, _e, preferLate: false);
        }

        private TimeSpan PauseBetween((int Start, int End)? before, (int Start, int End)? after, int start, int end)
        {
            var left = _env.Time((before is { } lb ? start - lb.Start : 0) + (after is { } la ? la.End - end : 0));
            var wanted = _keptPause < AddedPause ? _keptPause : AddedPause;
            if (left < MinimumPause && wanted > left) return wanted - left;
            return TimeSpan.Zero;
        }

        private readonly record struct TailBound(int Limit, int NextStart, int NextEnd, int MinAfterGap, bool HasNextWord);
    }
}

/// <summary>The level of a recording, mixed to mono, in equal windows.</summary>
public sealed class Envelope
{
    private readonly float[] _levels;

    public Envelope(float[] levelsDb, TimeSpan window)
    {
        _levels = levelsDb;
        WindowLength = window;
    }

    public TimeSpan WindowLength { get; }

    public int Count => _levels.Length;

    public double Level(int index) => _levels[Math.Clamp(index, 0, _levels.Length - 1)];

    public int Index(TimeSpan time) => (int)Math.Round(time / WindowLength);

    public int Windows(TimeSpan time) => (int)Math.Round(time / WindowLength);

    public TimeSpan Time(int index) => WindowLength * index;

    /// <summary>
    /// The window boundary in [<paramref name="from"/>, <paramref name="to"/>] with the least sound
    /// around it; of boundaries within a few dB of that, the latest one when <paramref name="late"/>
    /// is set (the end of a cut, so as much as possible of what is cut goes) and the earliest otherwise.
    /// </summary>
    public int Quietest(int from, int to, bool late)
    {
        if (Count <= 1) return 0;
        from = Math.Clamp(from, 1, Count - 1);
        to = Math.Clamp(to, from, Count - 1);
        double Around(int i) => Math.Max(_levels[i - 1], _levels[i]);
        double lowest = double.MaxValue;
        for (int i = from; i <= to; i++) lowest = Math.Min(lowest, Around(i));
        if (late)
        {
            for (int i = to; i >= from; i--)
            {
                if (Around(i) <= lowest + 3) return i;
            }
        }
        else
        {
            for (int i = from; i <= to; i++)
            {
                if (Around(i) <= lowest + 3) return i;
            }
        }

        return from;
    }

    /// <summary>
    /// Among boundaries in [<paramref name="from"/>, <paramref name="to"/>] within 3 dB of the
    /// quietest one, chooses the boundary closest to <paramref name="anchor"/>, breaking ties by
    /// <paramref name="preferLate"/>.
    /// </summary>
    internal int QuietestNear(int from, int to, int anchor, bool preferLate)
    {
        if (Count <= 1) return 0;
        from = Math.Clamp(from, 1, Count - 1);
        to = Math.Clamp(to, from, Count - 1);
        double Around(int i) => Math.Max(_levels[i - 1], _levels[i]);
        double lowest = double.MaxValue;
        for (int i = from; i <= to; i++) lowest = Math.Min(lowest, Around(i));

        int best = from;
        int bestDist = int.MaxValue;
        for (int i = from; i <= to; i++)
        {
            if (Around(i) > lowest + 3) continue;
            int dist = Math.Abs(i - anchor);
            if (dist < bestDist || (dist == bestDist && preferLate))
            {
                best = i;
                bestDist = dist;
            }
        }

        return best;
    }

    /// <summary>
    /// Below this level, in dBFS, a window counts as quiet: well above the room's own noise and
    /// well under the voice, worked out from the spread of levels over the whole recording.
    /// </summary>
    public double QuietLevel()
    {
        if (!_levels.Any(l => l > -110)) return -60;
        var clamped = _levels.Select(l => Math.Max(l, -75f)).OrderBy(l => l).ToArray();
        double floor = clamped[(int)(clamped.Length * 0.05)];
        var audible = _levels.Where(l => l > -60).OrderBy(l => l).ToArray();
        double voice = audible.Length > 0 ? audible[(int)(audible.Length * 0.9)] : clamped[(int)(clamped.Length * 0.9)];
        double spread = Math.Max(0, voice - floor);
        return Math.Min(voice - 18, floor + Math.Clamp(spread * 0.25, 6, Math.Max(6, spread - 18)));
    }

    public static Envelope Measure(ISampleProvider source, TimeSpan window, CancellationToken cancellationToken = default)
    {
        int rate = source.WaveFormat.SampleRate;
        int channels = source.WaveFormat.Channels;
        int windowFrames = Math.Max(1, (int)Math.Round(window.TotalSeconds * rate));
        var levels = new List<float>();
        var buffer = new float[windowFrames * channels * 100];
        double sum = 0;
        int inWindow = 0;
        int read;
        while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (int f = 0; f < read / channels; f++)
            {
                double mono = 0;
                for (int c = 0; c < channels; c++) mono += buffer[f * channels + c];
                mono /= channels;
                sum += mono * mono;
                if (++inWindow == windowFrames)
                {
                    levels.Add(ToDb(sum / inWindow));
                    sum = 0;
                    inWindow = 0;
                }
            }
        }

        if (inWindow > 0) levels.Add(ToDb(sum / inWindow));
        return new Envelope([.. levels], window);
    }

    private static float ToDb(double meanSquare) => meanSquare > 1e-12 ? (float)(10 * Math.Log10(meanSquare)) : -120f;
}
