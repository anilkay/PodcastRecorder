using NAudio.Wave;
using PodcastRecorder.Speech;
using PodcastRecorder.Video;

namespace PodcastRecorder.Audio.Tests;

public class VideoTests
{
    private static Sentence Said(string text, double start = 0, double end = 10) =>
        new(TimeSpan.FromSeconds(start), TimeSpan.FromSeconds(end), text);

    /// <summary>One sentence every <paramref name="seconds"/> seconds.</summary>
    private static List<Sentence> Talk(double seconds, params string[] sentences) =>
        sentences.Select((s, i) => Said(s, i * seconds, (i + 1) * seconds)).ToList();

    [Theory]
    [InlineData("Dinleyicilerin yüzde 40'ı telefon kullanıyor.", 40, "%40")]
    [InlineData("Dinleyicilerin %62,5'i memnun.", 62.5, "%62,5")]
    [InlineData("Yüzde kırk beşi bunu söyledi.", 45, "%45")]
    [InlineData("About 78 percent of listeners stay.", 78, "78%")]
    [InlineData("Bu ay 250 bin dinleyici geldi.", 250_000, "250 bin dinleyici")]
    [InlineData("Toplam 1.500 dolar harcadık.", 1500, "1.500 dolar")]
    [InlineData("We spent $2,500 on it.", 2500, "$2,500")]
    public void Finds_figures_as_they_were_said(string sentence, double value, string text)
    {
        var figure = Assert.Single(Figures.Find(sentence));
        Assert.Equal(value, figure.Value, 6);
        Assert.Equal(text, figure.Text);
    }

    [Theory]
    [InlineData("2024 yılında başladık.")]
    [InlineData("Saat 10:30 gibi buluştuk.")]
    [InlineData("Bu 3. bölüm oldu.")]
    public void Years_clocks_and_orders_are_not_figures(string sentence) => Assert.Empty(Figures.Find(sentence));

    [Fact]
    public void Figures_of_one_unit_become_a_chart_with_their_own_names()
    {
        var bars = ScenePlanner.Chart(Said("İstanbul yüzde 40, Ankara yüzde 25 ve İzmir yüzde 15 pay aldı."));
        Assert.Equal(["İstanbul", "Ankara", "İzmir"], bars.Select(b => b.Text));
        Assert.Equal([40d, 25, 15], bars.Select(b => b.Value!.Value));
        Assert.True(bars[0].At < bars[1].At && bars[1].At < bars[2].At);
    }

    [Fact]
    public void Names_after_the_figures_are_not_shifted_to_the_next_bar()
    {
        var bars = ScenePlanner.Chart(Said("Dinleyicilerin yüzde 62'si telefondan, yüzde 21'i bilgisayardan, yüzde 9'u hoparlörden dinliyor."));
        Assert.Equal([("Telefondan", 62d), ("Bilgisayardan", 21), ("Hoparlörden", 9)], bars.Select(b => (b.Text, b.Value!.Value)));
    }

    [Fact]
    public void Topics_are_nouns_in_their_shortest_form()
    {
        var talk = Talk(5, "Dinleyicilerin sorularını konuşuyoruz.", "Her dinleyici soru sorabilir.");
        var topics = ScenePlanner.Keywords(talk[..1], ScenePlanner.Frequencies(talk)).Select(k => k.Text).ToList();
        Assert.Contains("Dinleyici", topics);
        Assert.DoesNotContain("Konuşuyoruz", topics);
    }

    [Theory]
    [InlineData("Dinleyici", "dinlemek", false)]
    [InlineData("söyleşi", "söyleyen", false)]
    [InlineData("konuşmacı", "konuşuyor", false)]
    [InlineData("kalite", "kalitesi", true)]
    [InlineData("mikrofon", "mikrofonlardan", true)]
    public void Only_forms_of_one_word_share_a_stem(string a, string b, bool same) => Assert.Equal(same, Words.Stem(a) == Words.Stem(b));

    [Theory]
    [InlineData("Dinleyici anketi yaptık.", "Podcast dinlemek için zaman yok.", "Dinleyici", "Dinlemek")]
    [InlineData("Düzenlemeleri bitirdik.", "Kaydı düzenlemek kolay.", "Düzenlemeleri", "Düzenlemek")]
    public void A_verb_said_elsewhere_does_not_replace_a_topic(string first, string second, string topic, string verb)
    {
        var talk = Talk(5, first, second);
        var topics = ScenePlanner.Keywords(talk[..1], ScenePlanner.Frequencies(talk)).Select(k => k.Text).ToList();
        Assert.Contains(topic, topics);
        Assert.DoesNotContain(verb, topics);
    }

    [Fact]
    public void Years_name_the_bars()
    {
        var bars = ScenePlanner.Chart(Said("2024'te 100 bin dinleyici vardı, 2025'te 250 bin dinleyici oldu."));
        Assert.Equal(["2024", "2025"], bars.Select(b => b.Text));
        Assert.Equal([100_000d, 250_000], bars.Select(b => b.Value!.Value));
    }

    [Fact]
    public void Different_units_are_not_put_in_one_chart() =>
        Assert.Empty(ScenePlanner.Chart(Said("Mikrofon 500 lira tuttu, yüzde 20 indirim aldık.")));

    [Fact]
    public void Lists_become_points()
    {
        var items = ScenePlanner.List(Said("Başlamak için mikrofon, kulaklık, sessiz bir oda ve sabır lazım."));
        Assert.Equal(["Mikrofon", "Kulaklık", "Sessiz bir oda", "Sabır"], items.Select(i => i.Text));
    }

    [Theory]
    [InlineData("Mikrofon, kulaklık ve kamera lazım.", "Mikrofon", "Kulaklık", "Kamera")]
    [InlineData("Microphone, headphones and patience.", "Microphone", "Headphones", "Patience")]
    public void A_list_may_start_with_a_single_word(string sentence, params string[] expected)
    {
        Assert.Equal(expected, ScenePlanner.List(Said(sentence)).Select(i => i.Text));
        var scenes = ScenePlanner.Plan([Said(sentence, 5, 15)], "Deneme", TimeSpan.FromSeconds(20));
        Assert.Contains(scenes, s => s.Kind == SceneKind.Points);
    }

    /// <summary>Whatever is said, a plan comes out: short sentences, lone words, stray punctuation.</summary>
    [Fact]
    public void No_sentence_stops_the_planner()
    {
        string[] words = ["ve", "bir", "Mikrofon", "kamera", "yüzde", "40", "%5", "3.", "bin", "kişi", "2024'te", "ikincisi", "önce", "neden", "İstanbul'un", ",", "$5"];
        string[] joins = [" ", ", ", " ve ", ": "];
        string[] ends = [".", "?", "", ","];
        var random = new Random(7);
        for (int i = 0; i < 5000; i++)
        {
            var text = words[random.Next(words.Length)];
            for (int n = random.Next(8); n > 0; n--) text += joins[random.Next(joins.Length)] + words[random.Next(words.Length)];
            text += ends[random.Next(ends.Length)];
            var error = Record.Exception(() => ScenePlanner.Plan([Said(text, 5, 15)], "Deneme", TimeSpan.FromSeconds(20)));
            Assert.True(error is null, $"{text}: {error}");
        }
    }

    [Fact]
    public void A_turkish_talk_gets_fitting_scenes()
    {
        var talk = Talk(6,
            "Merhaba, bugün podcast kaydını konuşuyoruz.",
            "Ses kalitesi neden bu kadar önemli sizce?",
            "Telefon yüzde 62, bilgisayar yüzde 21 ve hoparlör yüzde 9 alıyor.",
            "Ses kalitesi bu yüzden dinleyiciyi doğrudan etkiliyor.",
            "Bizim düzenimiz çok basit.",
            "Birincisi, soruları önceden yazın.",
            "İkincisi, kaydı tek seferde bitirin.",
            "Üçüncüsü, sessizlikleri temizleyin.");
        var length = TimeSpan.FromSeconds(50);
        var scenes = ScenePlanner.Plan(talk, "Deneme", length);

        Assert.Equal(SceneKind.Opening, scenes[0].Kind);
        Assert.Contains(scenes, s => s.Kind == SceneKind.Question);
        Assert.Equal(3, Assert.Single(scenes, s => s.Kind == SceneKind.Chart).Items.Count);
        var steps = Assert.Single(scenes, s => s.Kind == SceneKind.Steps);
        Assert.Equal(["Soruları önceden yazın", "Kaydı tek seferde bitirin", "Sessizlikleri temizleyin"], steps.Items.Select(i => i.Text));
        AssertCovers(scenes, length);
    }

    [Fact]
    public void A_recording_without_speech_still_has_a_scene()
    {
        var scene = Assert.Single(ScenePlanner.Plan([], "Müzik", TimeSpan.FromSeconds(30)));
        Assert.Equal(TimeSpan.FromSeconds(30), scene.End);
    }

    private static void AssertCovers(IReadOnlyList<VideoScene> scenes, TimeSpan length)
    {
        Assert.Equal(TimeSpan.Zero, scenes[0].Start);
        Assert.Equal(length, scenes[^1].End);
        for (int i = 1; i < scenes.Count; i++) Assert.Equal(scenes[i - 1].End, scenes[i].Start);
    }

    [Fact]
    public void Sentences_are_joined_across_segments_and_split_inside_them()
    {
        var sentences = Sentences.Split(new Transcript(
        [
            new(TimeSpan.Zero, TimeSpan.FromSeconds(2), "Bu cümle"),
            new(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(6), "burada biter. Yenisi 3. bölüm gibi"),
            new(TimeSpan.FromSeconds(6), TimeSpan.FromSeconds(8), "devam eder."),
            new(TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(9), "[Müzik]"),
        ]));
        Assert.Equal(["Bu cümle burada biter.", "Yenisi 3. bölüm gibi devam eder."], sentences.Select(s => s.Text));
        Assert.Equal(TimeSpan.FromSeconds(8), sentences[1].End);
    }

    [Theory]
    [InlineData("Bugün 3. Bölüm ile devam ediyoruz.", 1)]
    [InlineData("1. Dünya Savaşı'nı konuşuyoruz.", 1)]
    [InlineData("Her şey 2024. Sonra değişti.", 2)]
    public void An_order_before_a_capital_does_not_end_a_sentence(string text, int count) =>
        Assert.Equal(count, Sentences.Split(new Transcript([new(TimeSpan.Zero, TimeSpan.FromSeconds(5), text)])).Count);

    [Fact]
    public void Reads_back_the_subtitles_the_app_writes()
    {
        var transcript = new Transcript([new(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2.5), "Merhaba"), new(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(4), "Dünya")]);
        Assert.Equal(transcript.Segments, Sentences.ParseSrt(transcript.ToSrt()).Segments);
    }

    [Fact]
    public void An_invented_number_from_the_model_is_not_drawn()
    {
        var talk = Talk(6, "Telefon yüzde 62 alıyor.", "Bilgisayar yüzde 21 alıyor.");
        const string answer = """
            ```json
            {"scenes":[
              {"from":1,"to":2,"kind":"chart","title":"Cihazlar","items":[{"text":"Telefon","line":1,"value":62,"valueText":"%62"},{"text":"Bilgisayar","line":2,"value":21,"valueText":"%21"}]},
              {"from":1,"to":2,"kind":"chart","title":"Uydurma","items":[{"text":"Telefon","line":1,"value":62,"valueText":"%62"},{"text":"Tablet","line":2,"value":17,"valueText":"%17"}]}]}
            ```
            """;
        var scenes = AiScenePlanner.Parse(answer, talk);
        Assert.Equal(SceneKind.Chart, scenes[0].Kind);
        Assert.Equal(SceneKind.Points, scenes[1].Kind);
        Assert.Null(scenes[1].Items[1].Value);
    }

    [Theory]
    [InlineData("Ankette 40 kişi vardı.", 40, "%40", "40 kişi", false)]
    [InlineData("Ankette 100 kişi vardı.", 100, "100 bin kişi", "100 kişi", false)]
    [InlineData("Dinleyicilerin yüzde 40'ı memnun.", 40, "40 kişi", "%40", true)]
    [InlineData("Toplam 2,5 milyon dinleyici var.", 2.5, "2,5", "2,5 milyon dinleyici", false)]
    [InlineData("40 kişi sordu, yüzde 40'ı memnun.", 40, "%40", "%40", true)]
    public void A_figure_from_the_model_is_written_as_it_was_said(string sentence, double value, string claimed, string shown, bool percent)
    {
        var answer = System.Text.Json.JsonSerializer.Serialize(new
        {
            scenes = new[] { new { from = 1, to = 1, kind = "number", title = "Anket", items = new[] { new { text = "Açıklama", line = 1, value, valueText = claimed } } } },
        });
        var item = Assert.Single(Assert.Single(AiScenePlanner.Parse(answer, [Said(sentence)])).Items);
        Assert.Equal(shown, item.ValueText);
        Assert.Equal(percent, item.IsPercent);
    }

    [Fact]
    public void Figures_of_different_units_from_the_model_are_listed_not_charted()
    {
        const string answer = """{"scenes":[{"from":1,"to":1,"kind":"chart","title":"Anket","items":[{"text":"Katılan","line":1,"value":40},{"text":"Memnun","line":1,"value":62}]}]}""";
        var scene = Assert.Single(AiScenePlanner.Parse(answer, [Said("Ankete 40 kişi katıldı, yüzde 62 memnun.")]));
        Assert.Equal(SceneKind.Points, scene.Kind);
        Assert.Equal(["Katılan: 40 kişi", "Memnun: %62"], scene.Items.Select(i => i.Text));
    }

    [Fact]
    public void Numbers_written_as_strings_are_read()
    {
        const string answer = """{"scenes":[{"from":"1","to":"1","kind":"number","title":"Pay","items":[{"text":"Telefon","line":"1","value":"62"}]}]}""";
        Assert.Equal(62, Assert.Single(AiScenePlanner.Parse(answer, [Said("Telefon yüzde 62 alıyor.")])).Items[0].Value);
    }

    /// <summary>Answers each request with the next of <paramref name="answers"/>; null refuses it.</summary>
    private sealed class FakeModel(params string?[] answers) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var answer = answers[Requests++];
            return Task.FromResult(answer is null
                ? new HttpResponseMessage(System.Net.HttpStatusCode.Unauthorized)
                : new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = System.Net.Http.Json.JsonContent.Create(new { choices = new[] { new { message = new { content = answer } } } }),
                });
        }
    }

    private const string OneScene = """{"scenes":[{"from":1,"to":90,"kind":"points","title":"Modelden","items":[{"text":"Bir","line":1},{"text":"İki","line":2}]}]}""";

    [Theory]
    [InlineData("bozuk yanıt", 3)]
    [InlineData(null, 2)]
    public async Task A_failed_part_is_planned_here_and_the_others_are_kept(string? second, int requests)
    {
        var talk = Talk(6, [.. Enumerable.Range(0, 200).Select(i => $"Mikrofon ve kulaklık konusunu anlatıyoruz {i}.")]);
        var model = new FakeModel(OneScene, second, OneScene);
        using var http = new HttpClient(model);
        var planner = new AiScenePlanner(http, PodcastRecorder.Speech.Providers.OpenAiEndpoint.OpenAi("test", "http://localhost/v1"), "test");

        var plan = await planner.PlanAsync(talk, "Deneme", TimeSpan.FromSeconds(1200));

        Assert.Equal(requests, model.Requests);
        Assert.NotNull(plan.Problem);
        Assert.True(plan.IsPartial);
        Assert.Contains(plan.Scenes, s => s.Title == "Modelden");
        Assert.Contains(plan.Scenes, s => s.Title != "Modelden" && s.Start > TimeSpan.FromSeconds(600));
        AssertCovers(plan.Scenes, TimeSpan.FromSeconds(1200));
    }

    [Fact]
    public async Task A_missing_srt_is_written_without_touching_the_text()
    {
        var folder = Directory.CreateTempSubdirectory("video").FullName;
        try
        {
            var audio = Path.Combine(folder, "kayıt.wav");
            await File.WriteAllTextAsync(Path.Combine(folder, "kayıt.txt"), "elle yazıldı");
            await VideoSource.KeepAsync(new Transcript([new(TimeSpan.Zero, TimeSpan.FromSeconds(1), "Merhaba")]), audio, CancellationToken.None);
            Assert.Equal("elle yazıldı", await File.ReadAllTextAsync(Path.Combine(folder, "kayıt.txt")));
            Assert.Single(Sentences.ParseSrt(await File.ReadAllTextAsync(Path.Combine(folder, "kayıt.srt"))).Segments);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData("özür dilerim")]
    [InlineData("{\"scenes\": [")]
    [InlineData("{\"scenes\": 5}")]
    public void A_broken_answer_is_reported(string answer) =>
        Assert.Throws<SpeechException>(() => AiScenePlanner.Parse(answer, [Said("Merhaba.")]));

    /// <summary>Every kind of scene, in all three shapes, including text far too long for its box.</summary>
    [Theory]
    [InlineData(640, 360)]
    [InlineData(360, 640)]
    [InlineData(360, 360)]
    public void Every_scene_draws(int width, int height)
    {
        var words = string.Join(' ', Enumerable.Repeat("çokuzunbirkelime", 20));
        var scenes = Enum.GetValues<SceneKind>().SelectMany(kind => new[] { 1, 2, 6 }.Select(n => (kind, n)))
            .Select((s, i) => new VideoScene(TimeSpan.FromSeconds(i), TimeSpan.FromSeconds(i + 1), s.kind, words,
                [.. Enumerable.Range(0, s.n).Select(k => new SceneItem(words, TimeSpan.FromSeconds(i), k * 20, $"%{k * 20}", true))]))
            .ToList();
        var length = TimeSpan.FromSeconds(scenes.Count);
        using var renderer = new SceneRenderer(new VideoPlan("Başlık", length, scenes, [Said(words, 0, 99)]), width, height);
        using var surface = SkiaSharp.SKSurface.Create(new SkiaSharp.SKImageInfo(width, height));
        for (double t = 0.1; t < scenes.Count; t += 0.4) renderer.Draw(surface.Canvas, TimeSpan.FromSeconds(t), new float[8], 0.5f);
        using var image = surface.Snapshot();
        using var pixels = SkiaSharp.SKBitmap.FromImage(image);
        Assert.NotEqual(pixels.GetPixel(0, 0), pixels.GetPixel(width / 2, height / 2));
    }

    /// <summary>Shown as skipped, not passed, where there is no ffmpeg (the Windows CI machine).</summary>
    private sealed class FfmpegFactAttribute : FactAttribute
    {
        public FfmpegFactAttribute()
        {
            if (!HasFfmpeg()) Skip = "ffmpeg is not installed";
        }
    }

    private static bool HasFfmpeg()
    {
        try
        {
            VideoExporter.FindEncoder();
            return true;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    [FfmpegFact]
    public async Task Writes_an_mp4_and_a_cancelled_one_leaves_nothing()
    {
        var folder = Directory.CreateTempSubdirectory("video").FullName;
        try
        {
            var wav = Path.Combine(folder, "kayıt.wav");
            await using (var writer = new WaveFileWriter(wav, new WaveFormat(44100, 16, 1)))
            {
                for (int i = 0; i < 44100 * 3; i++) writer.WriteSample(0.3f * MathF.Sin(i * 0.05f));
            }

            var length = VideoSource.Length(wav);
            var plan = new VideoPlan("Deneme", length, ScenePlanner.Plan([], "Deneme", length), []);
            var mp4 = Path.Combine(folder, "kayıt_video.mp4");
            await VideoExporter.ExportAsync(plan, wav, mp4, 320, 180);
            using (var file = TagLib.File.Create(mp4))
            {
                Assert.Equal(320, file.Properties.VideoWidth);
                Assert.InRange(file.Properties.Duration.TotalSeconds, 2.8, 3.3);
                Assert.Equal("Deneme", file.Tag.Title);
            }

            using var cancel = new CancellationTokenSource();
            var progress = new Immediate(() => cancel.Cancel());
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                VideoExporter.ExportAsync(plan, wav, Path.Combine(folder, "iptal.mp4"), 320, 180, progress, cancel.Token));
            Assert.Equal(2, Directory.GetFiles(folder).Length);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    private sealed class Immediate(Action action) : IProgress<double>
    {
        public void Report(double value) => action();
    }
}
