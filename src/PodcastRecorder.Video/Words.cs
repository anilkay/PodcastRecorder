using System.Globalization;
using System.Text.RegularExpressions;

namespace PodcastRecorder.Video;

/// <summary>Which words of a passage matter, in Turkish and English.</summary>
internal static partial class Words
{
    public static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    private static readonly HashSet<string> Stop = new(StringComparer.Ordinal);

    static Words()
    {
        const string turkish = """
            acaba ama ancak arada artık aslında aynı ayrıca bana bazen bazı bazıları belki ben beni benim beri bile bilir bir biraz birçok biri birkaç birlikte
            biz bize bizi bizim bir şey böyle böylece bu buna bunda bundan bunlar bunları bunların bunu bunun burada bugün bütün çok çünkü da daha de değil
            demek derken devam diye diyor diyorum dedi dedim diğer doğru dolayı dolayısıyla eden ederek edilen ediyor ediyoruz eğer en evet etmek etti falan
            fakat filan gibi gerek gerekiyor gerçekten göre hala hani hangi hatta hayır hem henüz hep hepsi her herhangi herkes hiç hiçbir için içinde ile
            ilgili ise işte kadar kendi kendine kez ki kim kimse lazım merhaba mesela mı mi mu mü nasıl ne neden nerede nereye niye niçin o olan olarak oldu
            olduğu olduğunu olduk olması olmak olmaz olsa olsun olur olacak oluyor oluyordu ona ondan onlar onları onların onu onun orada oysa öyle önce önemli
            pek peki rağmen sadece sana sanki sen senin siz sizin size sizi son sonra sonuç şey şeyi şeyler şimdi şöyle şu şunu tabii tam tamam tane tüm üzere
            üzerinde var vardı ve veya ya yani yapan yapıyor yapmak yapıyoruz yaptı yerine yine yok yoksa yüzde zaman zaten geliyor gidiyor istiyorum istiyor
            söylemek söyledi düşünüyorum bakalım hoş geldiniz geldi olabilir olmuş değildir vardır şekilde tarafından bölüm bölümde arkadaşlar dinleyiciler
            yıl yılında yılı gün günü ay saat dakika dinliyor kullanıyor ediyorlar ikinci birinci üçüncü ilk ilki
            """;
        const string english = """
            a about actually after again all also always am an and any are around as at back be because been before being both but by can come could did do does
            doing don done down each even every few first for from get gets getting go goes going gonna good got great had has have he hello her here him his how
            i if in into is it its just kind know last let like little lot made make many may maybe me mean more most much my need never new no not now of off
            okay on one only or other our out over people percent pretty put quite really right said same say saying second see she should so some something
            sort still such take than that the their them then there these they thing things think this those through time to today too two up us use very
            want was way we welcome well went were what when where which while who why will with work would yeah yes yet you your episode podcast year years
            day days hour hours minute minutes third
            """;
        foreach (var word in $"{turkish} {english}".Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) Stop.Add(word);
    }

    public static bool IsStop(string word) => Stop.Contains(Lower(word)) || Stop.Contains(word.ToLowerInvariant());

    public static string Lower(string word) => word.ToLower(Turkish);

    /// <summary>
    /// Turkish piles endings onto a word ("mikrofon", "mikrofonu", "mikrofonlardan"). The first
    /// six letters are enough to see they are the same one; five would mix "dinleyici" and "dinlemek".
    /// </summary>
    public static string Stem(string word)
    {
        var lower = Lower(word);
        return lower.Length > 6 ? lower[..6] : lower;
    }

    /// <summary>The words of a text that carry meaning, with where they are.</summary>
    public static IEnumerable<(string Word, int Index)> Content(string text) =>
        Word().Matches(text)
            .Where(m => m.Groups["w"].Value is { Length: >= 3 } w && !IsStop(w))
            .Select(m => (m.Groups["w"].Value, m.Index));

    /// <summary>"Konuşuyoruz", "başlamak": in a list of topics these say little.</summary>
    public static bool IsVerb(string word) => word.Length >= 7 && Verb().IsMatch(Lower(word));

    [GeneratedRegex(@"(?:[ıiuü]yor(?:um|sun|uz|sunuz|lar|du\p{L}*|muş\p{L}*)?|m[ae]k|[ae]ca[kğ]\p{L}*|[ae]ce[kğ]\p{L}*)$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Verb();

    public static string Capitalize(string text) =>
        text.Length == 0 ? text : char.ToUpper(text[0], CultureFor(text)) + text[1..];

    /// <summary>"istanbul" needs the Turkish İ, "internet of things" does not; the app's language decides.</summary>
    private static CultureInfo CultureFor(string text) =>
        text.Any(c => "çğıöşüÇĞİÖŞÜ".Contains(c)) ? Turkish : CultureInfo.CurrentUICulture;

    /// <summary>Endings after an apostrophe ("İstanbul'dan") are left out.</summary>
    [GeneratedRegex(@"(?<![\p{L}\d'’])(?<w>\p{L}[\p{L}-]*\p{L})(?:['’]\p{L}+)?", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Word();
}
