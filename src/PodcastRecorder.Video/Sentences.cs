using System.Globalization;
using System.Text.RegularExpressions;
using PodcastRecorder.Speech;

namespace PodcastRecorder.Video;

/// <summary>Turns transcript segments, which break anywhere, into timed sentences and caption lines.</summary>
public static partial class Sentences
{
    /// <summary>A pause this long ends a sentence even without punctuation.</summary>
    private static readonly TimeSpan LongPause = TimeSpan.FromSeconds(1.5);

    private const int MaxCharacters = 260;

    public static IReadOnlyList<Sentence> Split(Transcript transcript)
    {
        var sentences = new List<Sentence>();
        var text = new List<string>();
        TimeSpan start = default, end = default;

        void Flush()
        {
            if (text.Count > 0) sentences.Add(new Sentence(start, end, string.Join(' ', text)));
            text.Clear();
        }

        foreach (var segment in transcript.Segments.OrderBy(s => s.Start))
        {
            if (text.Count > 0 && segment.Start - end > LongPause) Flush();
            foreach (var part in Pieces(segment, SentenceEnd()))
            {
                if (IsNoise(part.Text)) continue;
                if (text.Count == 0) start = part.Start;
                text.Add(part.Text);
                end = part.End;
                if (part.Text[^1] is '.' or '!' or '?' or '…' || text.Sum(t => t.Length + 1) > MaxCharacters) Flush();
            }
        }

        Flush();
        return sentences;
    }

    /// <summary>Lines short enough to read while they are spoken.</summary>
    public static IReadOnlyList<Sentence> Captions(Transcript transcript, int maxCharacters = 84)
    {
        var captions = new List<Sentence>();
        foreach (var segment in transcript.Segments.OrderBy(s => s.Start))
        {
            var words = segment.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0 || IsNoise(segment.Text)) continue;
            int length = words.Sum(w => w.Length + 1);
            int lines = (int)Math.Ceiling(length / (double)maxCharacters);
            // Even lines: "84 + 3 characters" would flash the last word by.
            double target = length / (double)lines;
            int used = 0, lineStart = 0;
            var line = new List<string>();
            for (int i = 0; i < words.Length; i++)
            {
                line.Add(words[i]);
                used += words[i].Length + 1;
                if (i < words.Length - 1 && used - lineStart < target) continue;
                captions.Add(new Sentence(At(segment, lineStart / (double)length), At(segment, used / (double)length), string.Join(' ', line)));
                line.Clear();
                lineStart = used;
            }
        }

        return captions;
    }

    /// <summary>When the character at <paramref name="index"/> of a sentence is said, taking an even pace.</summary>
    internal static TimeSpan TimeAt(Sentence sentence, int index) =>
        sentence.Start + (sentence.End - sentence.Start) * (Math.Clamp(index, 0, sentence.Text.Length) / (double)Math.Max(sentence.Text.Length, 1));

    private static IEnumerable<Sentence> Pieces(TranscriptSegment segment, Regex boundary)
    {
        var text = segment.Text;
        int from = 0;
        foreach (Match match in boundary.Matches(text))
        {
            int to = match.Index + match.Length;
            if (Piece(from, to) is { } piece) yield return piece;
            from = to;
        }

        if (Piece(from, text.Length) is { } last) yield return last;

        Sentence? Piece(int a, int b) =>
            text[a..b].Trim() is { Length: > 0 } s ? new Sentence(At(segment, a / (double)text.Length), At(segment, b / (double)text.Length), s) : null;
    }

    private static TimeSpan At(TranscriptSegment segment, double fraction) => segment.Start + (segment.End - segment.Start) * fraction;

    /// <summary>"[Müzik]", "(gülüşmeler)", "♪": Whisper's notes, not speech.</summary>
    private static bool IsNoise(string text) =>
        !text.Any(char.IsLetterOrDigit) || (text[0] is '[' or '(' && text[^1] is ']' or ')') || text[0] == '♪';

    /// <summary>A full stop after a small number ("3. Bölüm") or a single letter ("A. Kaya") does not end a sentence.</summary>
    [GeneratedRegex(@"(?:(?<=\p{L}{2}|[%)""”'’])\.+|(?<=\d{3})\.(?=\s+\p{Lu})|(?<=\d)\.(?=\s*$)|[!?…]+)[""”'’)]*(?=\s|$)", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SentenceEnd();

    /// <summary>Reads SubRip subtitles, such as the .srt the app writes next to a recording.</summary>
    public static Transcript ParseSrt(string srt)
    {
        var segments = new List<TranscriptSegment>();
        foreach (var block in BlankLine().Split(srt.Replace("\r\n", "\n").TrimStart('\uFEFF')))
        {
            var lines = block.Split('\n');
            int i = Array.FindIndex(lines, l => l.Contains("-->", StringComparison.Ordinal));
            if (i < 0) continue;
            var times = lines[i].Split("-->");
            if (Time(times[0]) is not { } start || Time(times[1]) is not { } end || end <= start) continue;
            var text = string.Join(' ', lines[(i + 1)..]).Trim();
            if (text.Length > 0) segments.Add(new TranscriptSegment(start, end, text));
        }

        return new Transcript(segments);

        static TimeSpan? Time(string text) =>
            TimeSpan.TryParse(text.Trim().Split(' ')[0].Replace(',', '.'), CultureInfo.InvariantCulture, out var time) ? time : null;
    }

    [GeneratedRegex(@"\n\s*\n", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex BlankLine();
}
