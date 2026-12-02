using PodcastRecorder.Audio.Editing;

namespace PodcastRecorder.Audio.Tests;

public class CutRefinerTests
{
    private static readonly TimeSpan KeptPause = TimeSpan.FromSeconds(0.3);

    // Room noise under everything, so the quiet between sounds is not digital silence.
    private static Synth Room(double seconds) => Synth.Noise(seconds, -60);

    private static Synth Word(double seconds) => Synth.Tone(seconds, 220, 0.3).Mix(Room(seconds));

    private static Synth Hum(double seconds, double level = 0.15) => Synth.Tone(seconds, 140, level).Mix(Room(seconds));

    /// <summary>A hum whose level falls away over its last <paramref name="fade"/> seconds, like a trailing "ııı".</summary>
    private static Synth FadingHum(double seconds, double fade)
    {
        var hum = Hum(seconds);
        int rate = AudioFormat.SampleRate;
        long total = hum.Samples.Length / 2;
        long fadeFrames = (long)(fade * rate);
        for (long f = total - fadeFrames; f < total; f++)
        {
            float gain = (float)Math.Pow((double)(total - f) / fadeFrames, 2);
            hum.Samples[f * 2] *= gain;
            hum.Samples[f * 2 + 1] *= gain;
        }

        return hum;
    }

    private static IReadOnlyList<CutRegion> Refine(Synth audio, params CutRegion[] regions) =>
        CutRefiner.Refine(Envelope.Measure(audio.Provider(), CutRefiner.Window), regions, KeptPause);

    [Fact]
    public void A_filler_that_Whisper_ends_too_early_is_cut_to_the_end_of_its_tail()
    {
        // word 0–0.5, quiet 0.5–0.65, ııı 0.65–1.15 (fading from 0.95), quiet 1.15–1.35, word.
        var audio = Word(0.5).Then(Room(0.15)).Then(FadingHum(0.5, 0.2)).Then(Room(0.2)).Then(Word(0.6));

        var cut = Assert.Single(Refine(audio, new CutRegion(S(0.64), S(0.95), CutKind.Filler, "ııı")));

        Assert.InRange(cut.Start.TotalSeconds, 0.5, 0.645);
        Assert.InRange(cut.End.TotalSeconds, 1.16, 1.35);
        // About the kept pause is left where the filler was, split over both sides.
        double left = (cut.Start.TotalSeconds - 0.5) + (1.35 - cut.End.TotalSeconds);
        Assert.InRange(left, 0.26, 0.36);
    }

    [Fact]
    public void A_long_quiet_around_a_filler_is_shortened_to_the_kept_pause()
    {
        var audio = Word(0.5).Then(Room(0.6)).Then(Hum(0.4)).Then(Room(0.6)).Then(Word(0.5));

        var cut = Assert.Single(Refine(audio, new CutRegion(S(1.1), S(1.5), CutKind.Filler)));

        double left = (cut.Start.TotalSeconds - 0.5) + (2.1 - cut.End.TotalSeconds);
        Assert.InRange(left, 0.28, 0.32);
        Assert.True(cut.Start.TotalSeconds < 1.1 && cut.End.TotalSeconds > 1.5);
    }

    [Fact]
    public void The_next_word_is_not_swallowed_when_the_filler_runs_straight_into_it()
    {
        // ııı 0.65–1.0 then, with no gap, a louder word until 1.6.
        var audio = Word(0.5).Then(Room(0.15)).Then(Hum(0.35, 0.08)).Then(Word(0.6)).Then(Room(0.5));

        var cut = Assert.Single(Refine(audio, new CutRegion(S(0.65), S(1.0), CutKind.Filler)));

        Assert.InRange(cut.End.TotalSeconds, 0.98, 1.03);
    }

    [Fact]
    public void Words_that_would_touch_after_the_cut_get_a_short_pause()
    {
        // word, ııı and word again with no quiet anywhere between them.
        var audio = Word(0.5).Then(Hum(0.3, 0.08)).Then(Word(0.6)).Then(Room(0.3));

        var cut = Assert.Single(Refine(audio, new CutRegion(S(0.5), S(0.8), CutKind.Filler)));

        Assert.Equal(CutRefiner.AddedPause, cut.Pause);
    }

    [Fact]
    public void A_cut_that_leaves_a_natural_pause_gets_none_added()
    {
        var audio = Word(0.5).Then(Room(0.6)).Then(Hum(0.4)).Then(Room(0.6)).Then(Word(0.5));

        var cut = Assert.Single(Refine(audio, new CutRegion(S(1.1), S(1.5), CutKind.Filler)));

        Assert.Equal(TimeSpan.Zero, cut.Pause);
    }

    [Fact]
    public void A_repeat_ends_in_the_pause_before_the_second_attempt()
    {
        // first attempt 0.6–0.9, pause 0.9–1.2, second attempt from 1.2; Whisper starts it late.
        var audio = Room(0.6).Then(Word(0.3)).Then(Room(0.3)).Then(Word(0.6)).Then(Room(0.3));

        var cut = Assert.Single(Refine(audio, new CutRegion(S(0.6), S(1.25), CutKind.Repeat)));

        Assert.InRange(cut.End.TotalSeconds, 0.9, 1.2);
    }

    [Fact]
    public void Silence_cuts_and_cuts_with_nothing_heard_in_them_are_left_alone()
    {
        var audio = Word(0.5).Then(Room(1.5)).Then(Word(0.5));
        var silence = new CutRegion(S(0.65), S(1.85), CutKind.Silence);
        var empty = new CutRegion(S(1.0), S(1.2), CutKind.Filler);

        var refined = Refine(audio, silence, empty);

        Assert.Equal([silence, empty], refined);
    }

    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);
}
