using System.Globalization;
using System.Text.RegularExpressions;

namespace PodcastRecorder.Video;

/// <summary>A number said in a sentence, with what it counts.</summary>
/// <param name="Number">The number without its scale: 2.5 in "2,5 milyon".</param>
/// <param name="Unit">"%", a currency or the counted noun; figures are only drawn together when it is the same.</param>
internal sealed record Figure(int Index, int Length, double Value, string Text, string Unit, bool HasScale, double Number)
{
    public bool IsPercent => Unit == "%";
}

/// <summary>Finds figures in Turkish and English sentences.</summary>
internal static partial class Figures
{
    private static readonly Dictionary<string, double> Scales = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bin"] = 1e3, ["milyon"] = 1e6, ["milyar"] = 1e9, ["trilyon"] = 1e12,
        ["thousand"] = 1e3, ["million"] = 1e6, ["billion"] = 1e9, ["trillion"] = 1e12,
    };

    private static readonly Dictionary<string, string> Currencies = new(StringComparer.OrdinalIgnoreCase)
    {
        ["lira"] = "₺", ["tl"] = "₺", ["₺"] = "₺", ["dolar"] = "$", ["dollar"] = "$", ["dollars"] = "$", ["$"] = "$",
        ["euro"] = "€", ["euros"] = "€", ["avro"] = "€", ["€"] = "€",
    };

    private static readonly string[] Tens = ["", "on", "yirmi", "otuz", "kırk", "elli", "altmış", "yetmiş", "seksen", "doksan"];
    private static readonly string[] Ones = ["", "bir", "iki", "üç", "dört", "beş", "altı", "yedi", "sekiz", "dokuz"];

    public static IReadOnlyList<Figure> Find(string sentence)
    {
        var found = new List<Figure>();
        foreach (Match m in Number().Matches(sentence))
        {
            if (Parse(m.Groups["n"].Value) is not { } value) continue;
            var scale = m.Groups["scale"].Value;
            double unscaled = value;
            if (scale.Length > 0) value *= Scales[scale];
            bool percent = m.Groups["pre"].Success || m.Groups["post"].Success;
            var currency = m.Groups["cur"].Success ? m.Groups["cur"].Value : m.Groups["cur2"].Value;
            // A bare 1900–2099 is a year: it names something, it does not count it.
            if (!percent && scale.Length == 0 && currency.Length == 0 && IsYear(m.Groups["n"].Value)) continue;
            // "3. bölüm", "2'nci": an order, not an amount.
            if (!percent && m.Groups["ord"].Success) continue;

            string unit, text;
            var number = m.Groups["n"].Value + (scale.Length > 0 ? " " + scale : "");
            int length = m.Length;
            if (percent)
            {
                (unit, text) = ("%", Percent(m.Groups["n"].Value, signAfter: !m.Groups["pre"].Success));
            }
            else if (currency.Length > 0)
            {
                unit = Currencies[currency];
                text = m.Groups["cur"].Success ? currency + number : $"{number} {currency}";
            }
            else
            {
                // The counted noun: "250 bin dinleyici".
                var noun = Noun().Match(sentence, m.Index + m.Length);
                if (!noun.Success || m.Groups["suffix"].Success) continue;
                var word = noun.Groups["w"].Value;
                if (Words.IsStop(word)) continue;
                unit = Words.Stem(word);
                text = $"{number} {word}";
                length = noun.Index + noun.Length - m.Index;
            }

            found.Add(new Figure(m.Index, length, value, text, unit, scale.Length > 0, unscaled));
        }

        foreach (Match m in SpokenPercent().Matches(sentence))
        {
            int tens = Math.Max(Array.IndexOf(Tens, m.Groups["tens"].Value.ToLower(Words.Turkish)), 0);
            int ones = Math.Max(Array.IndexOf(Ones, m.Groups["ones"].Value.ToLower(Words.Turkish)), 0);
            int value = m.Groups["all"].Success ? 100 : tens * 10 + ones;
            if (value > 0) found.Add(new Figure(m.Index, m.Length, value, $"%{value}", "%", false, value));
        }

        return [.. found.OrderBy(f => f.Index)];
    }

    public static IEnumerable<string> Years(string sentence) =>
        Year().Matches(sentence).Select(m => m.Value);

    /// <summary>"1.500", "1,500" and "1500" are the same; "3,5" and "3.5" are three and a half.</summary>
    internal static double? Parse(string text)
    {
        var plain = text.Replace(',', '.');
        if (Grouped().Match(text) is { Success: true } grouped)
        {
            plain = grouped.Groups["int"].Value.Replace(".", "").Replace(",", "");
            if (grouped.Groups["frac"].Success) plain += "." + grouped.Groups["frac"].Value[1..];
        }

        return double.TryParse(plain, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    private static string Percent(string number, bool signAfter) => signAfter ? number + "%" : "%" + number;

    private static bool IsYear(string number) => number.Length == 4 && number[..2] is "19" or "20";

    [GeneratedRegex(@"(?<![\p{L}\d.,:/-])(?:(?<pre>%\s?|yüzde\s+)|(?<cur>[$€₺])\s?)?(?<n>\d{1,3}(?:[.,]\d{3})+(?:[.,]\d{1,2})?|\d+(?:[.,]\d+)?)(?![\d:/])(?<ord>\.(?=\s+\p{Ll})|['’]?(?:nci|ncı|ncu|ncü|inci|ıncı|uncu|üncü|st|nd|rd|th)\b)?(?:\s?(?<post>%|\spercent\b|percent\b))?(?:\s(?<scale>bin|milyon|milyar|trilyon|thousand|million|billion|trillion)(?!\p{L}))?(?:\s?(?<cur2>lira|tl|₺|dolar|dollars?|euros?|avro|€|\$))?(?<suffix>['’]?\p{L}+)?", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Number();

    [GeneratedRegex(@"\G\s(?<w>\p{L}{3,})", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Noun();

    [GeneratedRegex(@"(?<!\p{L})[Yy]üzde\s+(?:(?<all>yüz)(?!\p{L})|(?<tens>on|yirmi|otuz|kırk|elli|altmış|yetmiş|seksen|doksan)(?:\s*(?<ones>bir|iki|üç|dört|beş|altı|yedi|sekiz|dokuz))?|(?<ones>bir|iki|üç|dört|beş|altı|yedi|sekiz|dokuz)(?!\p{L}))", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SpokenPercent();

    [GeneratedRegex(@"^(?<int>\d{1,3}(?:(?<s>[.,])\d{3})(?:\k<s>\d{3})*)(?<frac>[.,]\d{1,2})?$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Grouped();

    [GeneratedRegex(@"(?<![\d.,])(?:19|20)\d{2}(?![\d.,]\d|\d)", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Year();
}
