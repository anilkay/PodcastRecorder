using System.Globalization;
using System.Text;
using PodcastRecorder.Audio.Editing;

namespace PodcastRecorder.Speech.Fillers;

/// <summary>
/// Finds restarts in a word-timed transcript: a phrase said twice in a row ("bugün sizinle, bugün
/// sizinle konuşacağız"), a single word said again after a hesitation ("ben, eee, ben"), and a word
/// broken off and started again ("kon- konuşacağız"). The first attempt is cut, the second stays.
/// It is deliberately cautious: a word doubled without a pause is left alone, as Turkish does that
/// on purpose ("yavaş yavaş", "güzel güzel").
/// </summary>
public static class RepeatMatcher
{
    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    /// <summary>The longest phrase looked for, in words.</summary>
    public const int MaximumWords = 6;

    /// <summary>The second attempt must start within this long of the first one ending.</summary>
    public static TimeSpan MaximumGap { get; } = TimeSpan.FromSeconds(2);

    /// <summary>A single word counts as a restart only after a pause at least this long (or a filler).</summary>
    public static TimeSpan SingleWordPause { get; } = TimeSpan.FromSeconds(0.25);

    public static IReadOnlyList<CutRegion> Match(IReadOnlyList<TimedWord> words, IReadOnlySet<string> fillers, TimeSpan? padding = null)
    {
        var pad = padding ?? FillerMatcher.DefaultPadding;
        // Fillers do not break a repeat; they sit inside the cut.
        var spoken = SpokenWords(words, fillers);

        var regions = new List<CutRegion>();
        int at = 0;
        while (at < spoken.Count)
        {
            int length = RepeatAt(words, spoken, at, fillers);
            if (length == 0)
            {
                at++;
                continue;
            }

            AddRepeat(words, spoken, at, length, pad, regions);
            at += length;
        }

        return regions;
    }

    private static List<(int Index, string Key)> SpokenWords(IReadOnlyList<TimedWord> words, IReadOnlySet<string> fillers)
    {
        var spoken = new List<(int Index, string Key)>();
        for (int i = 0; i < words.Count; i++)
        {
            if (FillerMatcher.IsFiller(words[i].Text, fillers)) continue;
            var key = Key(words[i].Text);
            if (key.Length > 0) spoken.Add((i, key));
        }

        return spoken;
    }

    private static void AddRepeat(IReadOnlyList<TimedWord> words, List<(int Index, string Key)> spoken, int at, int length,
        TimeSpan pad, List<CutRegion> regions)
    {
        int first = spoken[at].Index;
        int second = spoken[at + length].Index;
        var run = Enumerable.Range(at, length).Select(k => words[spoken[k].Index]).ToList();
        var start = words[first].Start - pad;
        var earliest = first > 0 ? words[first - 1].End : TimeSpan.Zero;
        if (start < earliest) start = earliest < words[first].Start ? earliest : words[first].Start;
        var end = words[second].Start;
        if (end <= start) return;
        regions.Add(new CutRegion(start, end, CutKind.Repeat,
            string.Join(' ', run.Select(w => w.Text.Trim())), run.Average(w => w.Probability)));
    }

    /// <summary>How many words starting at <paramref name="at"/> are said again right after; 0 for none.</summary>
    private static int RepeatAt(IReadOnlyList<TimedWord> words, List<(int Index, string Key)> spoken, int at, IReadOnlySet<string> fillers)
    {
        int phrase = RepeatedPhraseLength(words, spoken, at, fillers);
        if (phrase > 0) return phrase;
        return IsBrokenOffWord(words, spoken, at) ? 1 : 0;
    }

    private static int RepeatedPhraseLength(IReadOnlyList<TimedWord> words, List<(int Index, string Key)> spoken, int at, IReadOnlySet<string> fillers)
    {
        for (int n = Math.Min(MaximumWords, (spoken.Count - at) / 2); n >= 1; n--)
        {
            var lastOfFirst = words[spoken[at + n - 1].Index];
            if (EndsSentence(lastOfFirst.Text)) continue;
            var firstOfSecond = words[spoken[at + n].Index];
            var gap = firstOfSecond.Start - lastOfFirst.End;
            if (gap > MaximumGap) continue;

            bool same = true;
            for (int k = 0; k < n && same; k++) same = spoken[at + k].Key == spoken[at + n + k].Key;
            if (!same) continue;

            if (n > 1) return n;
            if (IsSingleWordRepeat(words, spoken, at, fillers, gap)) return 1;
        }

        return 0;
    }

    private static bool IsSingleWordRepeat(IReadOnlyList<TimedWord> words, List<(int Index, string Key)> spoken, int at,
        IReadOnlySet<string> fillers, TimeSpan gap)
    {
        // One word: only with a real filler hesitation in between or after a pause, and not for one-letter words.
        bool fillerBetween = false;
        for (int k = spoken[at].Index + 1; k < spoken[at + 1].Index; k++)
        {
            if (FillerMatcher.IsFiller(words[k].Text, fillers))
            {
                fillerBetween = true;
                break;
            }
        }

        return spoken[at].Key.Length >= 2 && (fillerBetween || gap >= SingleWordPause);
    }

    private static bool IsBrokenOffWord(IReadOnlyList<TimedWord> words, List<(int Index, string Key)> spoken, int at)
    {
        // A word broken off ("kon-") and then said in full.
        if (at + 1 >= spoken.Count) return false;
        var text = words[spoken[at].Index].Text.Trim();
        var next = spoken[at + 1].Key;
        var key = spoken[at].Key;
        bool brokenOff = text.EndsWith('-') || text.EndsWith('\u2013') || text.EndsWith('\u2014');
        return brokenOff && next.Length > key.Length && next.StartsWith(key, StringComparison.Ordinal)
            && words[spoken[at + 1].Index].Start - words[spoken[at].Index].End <= MaximumGap;
    }

    private static bool EndsSentence(string text)
    {
        var trimmed = text.TrimEnd();
        if (trimmed.Length == 0) return false;
        char last = trimmed[^1];
        if (last is '?' or '!') return true;
        // Single period ends a sentence; ellipses ("..", "...", "…") often mark hesitations.
        return last == '.' && (trimmed.Length < 2 || trimmed[^2] != '.');
    }

    /// <summary>Turkish lower case, letters and digits only.</summary>
    internal static string Key(string word) =>
        string.Concat(word.ToLower(Turkish).Where(char.IsLetterOrDigit));
}
