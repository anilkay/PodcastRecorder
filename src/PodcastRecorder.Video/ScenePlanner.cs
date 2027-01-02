using System.Text.RegularExpressions;

namespace PodcastRecorder.Video;

/// <summary>
/// Decides what the video shows from the transcript alone, on this computer: figures become
/// charts, lists become cards, "first… then…" a flow, questions and telling sentences are shown as
/// said, and everything else gets its keywords. Nothing is shown that was not said.
/// </summary>
public static partial class ScenePlanner
{
    internal static readonly TimeSpan OpeningLength = TimeSpan.FromSeconds(4);
    private static readonly TimeSpan MinimumScene = TimeSpan.FromSeconds(3);
    private const double TargetSeconds = 11;
    private const double MaximumSeconds = 20;
    private const int MaximumItems = 5;

    public static IReadOnlyList<VideoScene> Plan(IReadOnlyList<Sentence> sentences, string title, TimeSpan length) =>
        Arrange(Scenes(sentences), title, length);

    /// <summary>The scenes of a passage, before they are fitted to the recording.</summary>
    internal static List<VideoScene> Scenes(IReadOnlyList<Sentence> sentences)
    {
        var weights = Frequencies(sentences);
        var scenes = new List<VideoScene>();
        SceneKind? previous = null;
        foreach (var block in Blocks(sentences))
        {
            var scene = PlanBlock(block, weights, previous);
            if (scene is null) continue;
            scenes.Add(scene);
            previous = scene.Kind;
        }

        return scenes;
    }

    /// <summary>Puts the opening in front and closes the gaps, so something is always on screen.</summary>
    internal static IReadOnlyList<VideoScene> Arrange(IEnumerable<VideoScene> planned, string title, TimeSpan length)
    {
        var opening = TimeSpan.FromTicks(Math.Min(OpeningLength.Ticks, length.Ticks / 3));
        var scenes = new List<VideoScene> { new(TimeSpan.Zero, length, SceneKind.Opening, title, []) };
        foreach (var scene in planned.OrderBy(s => s.Start))
        {
            var start = scene.Start < opening ? opening : scene.Start;
            var last = scenes[^1];
            if (length - start < MinimumScene) continue;
            if (scenes.Count > 1 && start - last.Start < MinimumScene)
            {
                // Too short to read: the one that came first stays.
                continue;
            }

            scenes[^1] = last with { End = start };
            scenes.Add(scene with { Start = start, End = length });
        }

        return scenes;
    }

    /// <summary>Passages of about ten seconds, cut between sentences.</summary>
    internal static IEnumerable<IReadOnlyList<Sentence>> Blocks(IReadOnlyList<Sentence> sentences)
    {
        var block = new List<Sentence>();
        foreach (var sentence in sentences)
        {
            if (block.Count > 0)
            {
                double now = (block[^1].End - block[0].Start).TotalSeconds;
                double with = (sentence.End - block[0].Start).TotalSeconds;
                // A list in progress ("İkincisi…") stays in one scene if it can.
                bool continues = Ordinal().IsMatch(sentence.Text) && block.Any(s => Ordinal().IsMatch(s.Text)) && with < 2 * MaximumSeconds;
                if (!continues && (now >= TargetSeconds || with > MaximumSeconds))
                {
                    yield return block;
                    block = [];
                }
            }

            block.Add(sentence);
        }

        if (block.Count > 0) yield return block;
    }

    private static VideoScene? PlanBlock(IReadOnlyList<Sentence> block, Dictionary<string, Term> weights, SceneKind? previous)
    {
        var start = block[0].Start;
        var end = block[^1].End;
        var keywords = Keywords(block, weights);
        var title = Title(block, weights, []);
        VideoScene Scene(SceneKind kind, string heading, IReadOnlyList<SceneItem> items) => new(start, end, kind, heading, items);

        if (Steps(block) is { Count: >= 2 } steps) return Scene(SceneKind.Steps, Introduction(block) ?? title, steps);
        foreach (var sentence in block)
        {
            if (Chart(sentence) is { Count: >= 2 } bars) return Scene(SceneKind.Chart, Title([sentence], weights, bars), bars);
        }

        // Percentages and large amounts say something by themselves; "3 kişi" does not.
        var figure = block.SelectMany(s => Figures.Find(s.Text).Select(f => (Sentence: s, Figure: f)))
            .Where(f => f.Figure.IsPercent ? f.Figure.Value <= 100 : f.Figure.HasScale || f.Figure.Value >= 50 || f.Figure.Unit is "₺" or "$" or "€")
            .OrderByDescending(f => f.Figure.IsPercent).ThenByDescending(f => f.Figure.Value)
            .FirstOrDefault();
        if (figure.Figure is { } f)
        {
            return Scene(SceneKind.Number, Title([figure.Sentence], weights, []),
                [new SceneItem(Shorten(figure.Sentence.Text, 130), Sentences.TimeAt(figure.Sentence, f.Index), f.Value, f.Text, f.IsPercent)]);
        }

        foreach (var sentence in block)
        {
            if (List(sentence) is { Count: >= 3 } points) return Scene(SceneKind.Points, Title([sentence], weights, points), points);
        }

        if (previous != SceneKind.Question
            && block.FirstOrDefault(s => s.Text.TrimEnd('"', '”', ' ').EndsWith('?') && s.Text.Length is >= 15 and <= 150) is { } question)
        {
            return Scene(SceneKind.Question, title, [new SceneItem(question.Text, question.Start)]);
        }

        var quote = block.Where(s => s.Text.Length is >= 35 and <= 150)
            .OrderByDescending(s => Score(s, weights)).FirstOrDefault();
        if (quote is not null && (previous == SceneKind.Keywords || keywords.Count < 3))
        {
            return Scene(SceneKind.Quote, title, [new SceneItem(quote.Text, quote.Start)]);
        }

        if (keywords.Count >= 2) return Scene(SceneKind.Keywords, title, keywords);
        return quote is null ? null : Scene(SceneKind.Quote, title, [new SceneItem(quote.Text, quote.Start)]);
    }

    /// <summary>The main word of a passage, and a second one if it was said more than once.</summary>
    /// <param name="shown">What the scene lists anyway; a heading that repeats it says nothing.</param>
    private static string Title(IReadOnlyList<Sentence> passage, Dictionary<string, Term> weights, IReadOnlyList<SceneItem> shown)
    {
        var used = shown.SelectMany(i => Words.Content(i.Text)).Select(w => Words.Stem(w.Word)).ToHashSet();
        var words = Keywords(passage, weights).Where(k => !used.Contains(Words.Stem(k.Text))).ToList();
        return string.Join(" · ", words.Where((k, i) => i == 0 || (i == 1 && k.Value >= 2.7)).Select(k => k.Text));
    }

    /// <summary>"Here is the routine that works for us.", said right before the first step.</summary>
    private static string? Introduction(IReadOnlyList<Sentence> block)
    {
        int first = block.TakeWhile(s => !Ordinal().IsMatch(s.Text)).Count();
        return first > 0 && first < block.Count && block[first - 1].Text is { Length: <= 60 } text ? text.TrimEnd('.', ':', ' ') : null;
    }

    /// <summary>How often a word is said in the whole recording, and the form with the fewest endings ("dinleyici"), a noun if there is one.</summary>
    internal sealed record Term(int Count, string Form);

    internal static Dictionary<string, Term> Frequencies(IReadOnlyList<Sentence> sentences) =>
        sentences.SelectMany(s => Words.Content(s.Text)).GroupBy(w => Words.Stem(w.Word))
            .ToDictionary(g => g.Key, g => new Term(g.Count(), g.Select(w => w.Word).OrderBy(Words.IsVerb).ThenBy(w => w.Length).First()));

    /// <summary>The words said most here; ones that return through the recording count a little more.</summary>
    internal static IReadOnlyList<SceneItem> Keywords(IReadOnlyList<Sentence> block, Dictionary<string, Term> weights) =>
        block.SelectMany(s => Words.Content(s.Text).Where(w => !Words.IsVerb(w.Word)).Select(w => (w.Word, At: Sentences.TimeAt(s, w.Index), Name: w.Index > 0 && char.IsUpper(w.Word[0]))))
            .GroupBy(w => Words.Stem(w.Word))
            .Select(g => (
                Text: Words.Capitalize(weights.TryGetValue(g.Key, out var term) ? term.Form : g.First().Word),
                At: g.Min(w => w.At),
                Weight: g.Count() + 0.4 * Math.Log2(1 + (term?.Count ?? 0)) + (g.Any(w => w.Name) ? 0.8 : 0) + Math.Min(g.Max(w => w.Word.Length), 10) * 0.05))
            .OrderByDescending(k => k.Weight).ThenBy(k => k.At)
            .Take(MaximumItems + 1)
            .Select(k => new SceneItem(k.Text, k.At, k.Weight))
            .ToList();

    private static double Score(Sentence sentence, Dictionary<string, Term> weights)
    {
        var words = Words.Content(sentence.Text).ToList();
        return words.Count == 0 ? 0 : words.Sum(w => weights.GetValueOrDefault(Words.Stem(w.Word))?.Count ?? 0) / Math.Sqrt(words.Count);
    }

    /// <summary>"Birincisi… İkincisi…", "First… Second… Finally…", one sentence or clause each.</summary>
    private static List<SceneItem> Steps(IReadOnlyList<Sentence> block)
    {
        var steps = new List<SceneItem>();
        foreach (var sentence in block)
        {
            var marks = Ordinal().Matches(sentence.Text);
            for (int i = 0; i < marks.Count; i++)
            {
                int from = marks[i].Index + marks[i].Length;
                int to = i + 1 < marks.Count ? marks[i + 1].Index : sentence.Text.Length;
                var text = Shorten(sentence.Text[from..to].Trim(' ', ',', ':', ';', '.', '-', '–'), 70);
                if (text.Length >= 3) steps.Add(new SceneItem(Words.Capitalize(text), Sentences.TimeAt(sentence, marks[i].Index)));
            }
        }

        return steps.Count > MaximumItems ? steps[..MaximumItems] : steps;
    }

    /// <summary>Two or more figures of the same unit in a sentence, each with words of its own to name it.</summary>
    internal static List<SceneItem> Chart(Sentence sentence)
    {
        var group = Figures.Find(sentence.Text).GroupBy(f => f.Unit).OrderByDescending(g => g.Count()).FirstOrDefault();
        if (group is null || group.Count() < 2) return [];
        var figures = group.Take(MaximumItems + 1).ToList();
        // "Telefon yüzde 62, bilgisayar yüzde 21" names them before the figure, "yüzde 62'si telefondan,
        // yüzde 21'i bilgisayardan" after it. One order holds for the whole sentence: mixing them
        // would put a figure under its neighbour's name.
        return Bars(before: true) ?? Bars(before: false) ?? [];

        List<SceneItem>? Bars(bool before)
        {
            var bars = new List<SceneItem>();
            for (int i = 0; i < figures.Count; i++)
            {
                var figure = figures[i];
                int after = figure.Index + figure.Length;
                int next = i + 1 < figures.Count ? figures[i + 1].Index : sentence.Text.Length;
                int previous = i > 0 ? figures[i - 1].Index + figures[i - 1].Length : 0;
                var label = before
                    ? Label(LastClause(sentence.Text[previous..figure.Index]), fromEnd: true)
                    : Label(FirstClause(sentence.Text[after..next]), fromEnd: false);
                // A figure that cannot be named, or two with one name, would make a chart nobody can read.
                if (label.Length == 0 || bars.Any(b => b.Text == label)) return null;
                bars.Add(new SceneItem(label, Sentences.TimeAt(sentence, figure.Index), figure.Value, figure.Text, figure.IsPercent));
            }

            return bars;
        }
    }

    private static string Label(string clause, bool fromEnd)
    {
        if (Figures.Years(clause).LastOrDefault() is { } year) return year;
        var words = Words.Content(clause).Select(w => w.Word).ToList();
        return Words.Capitalize(string.Join(' ', fromEnd ? words.TakeLast(2) : words.Take(2)));
    }

    private static string LastClause(string text) => Clause().Split(text) is { Length: > 0 } parts ? parts[^1] : text;

    private static string FirstClause(string text) => Clause().Split(text) is { Length: > 0 } parts ? parts[0] : text;

    /// <summary>"Mikrofon, kulaklık, ses kartı ve sessiz bir oda": three or more short items in a row.</summary>
    internal static List<SceneItem> List(Sentence sentence)
    {
        var match = Listing().Match(sentence.Text);
        if (!match.Success) return [];
        var items = new List<SceneItem>();
        foreach (Capture capture in match.Groups["item"].Captures)
        {
            var words = capture.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
            // The sentence runs into its first item ("Başlamak için mikrofon, …") and out of its last one.
            if (items.Count == 0 && words[..^1].FindLastIndex(Words.IsStop) is >= 0 and var run) words.RemoveRange(0, run + 1);
            while (words.Count > 1 && Words.IsStop(words[0])) words.RemoveAt(0);
            while (words.Count > 1 && Words.IsStop(words[^1])) words.RemoveAt(words.Count - 1);
            var text = string.Join(' ', words);
            if (text.Length < 3 || !Words.Content(text).Any()) return [];
            items.Add(new SceneItem(Words.Capitalize(text), Sentences.TimeAt(sentence, capture.Index)));
        }

        return items.Count > MaximumItems ? items[..MaximumItems] : items;
    }

    internal static string Shorten(string text, int maximum)
    {
        text = text.Trim();
        if (text.Length <= maximum) return text;
        int cut = text.LastIndexOf(' ', maximum - 1);
        return text[..(cut > maximum / 2 ? cut : maximum - 1)].TrimEnd(',', ';', ':', ' ') + "…";
    }

    [GeneratedRegex(@"(?<!\p{L})(?:[Bb]irincisi|[İi]lk olarak|[İi]lki|[İi]kincisi|[İi]kinci olarak|[Üü]çüncüsü|[Üü]çüncü olarak|[Dd]ördüncüsü|[Bb]eşincisi|[Ss]on olarak|[Ss]onuncusu|(?:[Öö]nce|[Öö]ncelikle|[Aa]rdından|[Dd]aha sonra)(?=,?\s)|[Ff]irst(?:ly)?,|[Ss]econd(?:ly)?,|[Tt]hird(?:ly)?,|[Ff]ourth(?:ly)?,|[Ff]inally,|[Ll]astly,)(?!\p{L})", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Ordinal();

    [GeneratedRegex(@"[,;:–](?=\s)|\s(?:ve|ise|ama|fakat|ancak|and|but|while|whereas)\s", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Clause();

    [GeneratedRegex(@"(?:^|[:\s])(?<item>\p{L}[\p{L}'’-]*(?:\s[\p{L}'’-]+){0,2}),(?:\s(?<item>\p{L}[\p{L}'’-]*(?:\s[\p{L}'’-]+){0,3}),)*\s(?<item>\p{L}[\p{L}'’-]*(?:\s[\p{L}'’-]+){0,2}?),?\s(?:ve|veya|ya da|and|or)\s(?<item>\p{L}[\p{L}'’-]*(?:\s[\p{L}'’-]+){0,1})", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Listing();
}
