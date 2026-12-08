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

    private static IReadOnlyList<CutRegion> Refine(Synth audio, IReadOnlyList<TimeRange> words, params CutRegion[] regions) =>
        CutRefiner.Refine(Envelope.Measure(audio.Provider(), CutRefiner.Window), regions, KeptPause, words);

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

    [Fact]
    public void A_filler_running_into_a_quiet_short_next_word_does_not_swallow_it()
    {
        // word 0-0.5, quiet 0.5-0.7, ııı 0.7-1.0 (0.15), quiet-same-level next word "bir" 1.0-1.15 (0.12), pause 1.15-1.5, word 1.5-2.0.
        var audio = Word(0.5).Then(Room(0.2)).Then(Hum(0.3, 0.15)).Then(Hum(0.15, 0.12)).Then(Room(0.35)).Then(Word(0.5));
        TimeRange[] words = [new(S(0.0), S(0.5)), new(S(0.7), S(1.0)), new(S(1.0), S(1.15)), new(S(1.5), S(2.0))];

        var cut = Assert.Single(Refine(audio, words, new CutRegion(S(0.7), S(1.0), CutKind.Filler, "ııı")));

        Assert.InRange(cut.End.TotalSeconds, 0.96, 1.03);
    }

    [Fact]
    public void A_filler_into_a_word_with_an_internal_dip_does_not_chop_the_word()
    {
        // ııı 0.7-1.0, next word 1.0-1.45 with a 20 ms stop-consonant closure dip at 1.12-1.14, pause 1.45-1.7.
        var nextWordPart1 = Synth.Tone(0.12, 220, 0.16).Mix(Room(0.12));
        var nextWordPart2 = Synth.Tone(0.31, 220, 0.16).Mix(Room(0.31));
        var audio = Word(0.5).Then(Room(0.2)).Then(Hum(0.3, 0.18)).Then(nextWordPart1).Then(Room(0.02)).Then(nextWordPart2).Then(Room(0.25)).Then(Word(0.5));
        TimeRange[] words = [new(S(0.0), S(0.5)), new(S(0.7), S(1.0)), new(S(1.0), S(1.45)), new(S(1.7), S(2.2))];

        var cut = Assert.Single(Refine(audio, words, new CutRegion(S(0.7), S(1.0), CutKind.Filler, "ııı")));

        Assert.InRange(cut.End.TotalSeconds, 0.96, 1.03);
    }

    [Fact]
    public void A_filler_tail_fading_into_a_pause_cuts_full_tail_even_when_next_word_is_glued()
    {
        // ııı 0.7-1.2 (fading from 1.0), quiet 1.2-1.4, next word 1.4-1.9; Whisper glued nextWord.Start to 1.0.
        var audio = Word(0.5).Then(Room(0.2)).Then(FadingHum(0.5, 0.2)).Then(Room(0.2)).Then(Word(0.5));
        TimeRange[] words = [new(S(0.0), S(0.5)), new(S(0.7), S(1.0)), new(S(1.0), S(1.9))];

        var cut = Assert.Single(Refine(audio, words, new CutRegion(S(0.7), S(1.0), CutKind.Filler, "ııı")));

        Assert.InRange(cut.End.TotalSeconds, 1.21, 1.40);
    }

    [Fact]
    public void A_short_previous_word_right_before_a_cut_is_not_swallowed()
    {
        // pause 0.3-0.5, short word "ve" 0.5-0.56, filler 0.56-0.9, pause 0.9-1.2, word 1.2-1.7.
        var audio = Word(0.3).Then(Room(0.2)).Then(Synth.Tone(0.06, 220, 0.2)).Then(Hum(0.34, 0.15)).Then(Room(0.3)).Then(Word(0.5));
        TimeRange[] words = [new(S(0.0), S(0.3)), new(S(0.5), S(0.56)), new(S(0.56), S(0.9)), new(S(1.2), S(1.7))];

        var cut = Assert.Single(Refine(audio, words, new CutRegion(S(0.56), S(0.9), CutKind.Filler, "eee")));

        Assert.True(cut.Start.TotalSeconds >= 0.53, $"cut started too early at {cut.Start.TotalSeconds:F3}s");
    }

    [Fact]
    public void A_repeat_starting_on_previous_word_tail_finds_the_gap_forward_instead_of_clipping_backwards()
    {
        // prev word 0-0.58, quiet 0.58-0.70, repeat 0.70-1.10, quiet 1.10-1.30, second attempt 1.30-1.80.
        // Whisper placed repeat start at 0.54 (on prev word tail).
        var audio = Word(0.58).Then(Room(0.12)).Then(Word(0.4)).Then(Room(0.2)).Then(Word(0.5)).Then(Room(0.3));
        TimeRange[] words = [new(S(0.0), S(0.54)), new(S(0.54), S(1.1)), new(S(1.3), S(1.8))];

        var cut = Assert.Single(Refine(audio, words, new CutRegion(S(0.54), S(1.3), CutKind.Repeat)));

        Assert.InRange(cut.Start.TotalSeconds, 0.58, 0.70);
    }

    [Fact]
    public void A_repeat_with_late_second_attempt_start_still_finds_the_pause_before_it()
    {
        // first attempt 0.5-0.8, pause 0.8-1.05, second attempt 1.05-1.6; Whisper starts second attempt at 1.25 (200 ms late).
        var audio = Room(0.5).Then(Word(0.3)).Then(Room(0.25)).Then(Word(0.55)).Then(Room(0.3));
        TimeRange[] words = [new(S(0.5), S(0.8)), new(S(1.25), S(1.6))];

        var cut = Assert.Single(Refine(audio, words, new CutRegion(S(0.5), S(1.25), CutKind.Repeat)));

        Assert.InRange(cut.End.TotalSeconds, 0.80, 1.05);
    }

    [Fact]
    public void Continuous_transition_with_quieter_neighbor_stays_near_cut_boundary()
    {
        // prev word 0.0-0.5 (quiet-ish 0.06), filler 0.5-0.9 (louder 0.30), next word 0.9-1.4 (quiet-ish 0.06), then room.
        var audio = Synth.Tone(0.5, 220, 0.06).Then(Hum(0.4, 0.30)).Then(Synth.Tone(0.5, 220, 0.06)).Then(Room(0.5));
        TimeRange[] words = [new(S(0.0), S(0.5)), new(S(0.5), S(0.9)), new(S(0.9), S(1.4))];

        var cut = Assert.Single(Refine(audio, words, new CutRegion(S(0.5), S(0.9), CutKind.Filler, "ııı")));

        Assert.InRange(cut.Start.TotalSeconds, 0.48, 0.54);
        Assert.InRange(cut.End.TotalSeconds, 0.86, 0.92);
    }

    [Fact]
    public void A_single_window_envelope_does_not_throw()
    {
        var envelope = new Envelope([-30f], CutRefiner.Window);

        Assert.Equal(0, envelope.Quietest(0, 0, late: false));
        var region = new CutRegion(TimeSpan.Zero, CutRefiner.Window, CutKind.Filler, "eee");
        var refined = CutRefiner.Refine(envelope, [region], KeptPause);

        Assert.Single(refined);
    }

    [Fact]
    public void QuietLevel_handles_rnnoise_digital_silence_without_rising_into_speech()
    {
        var levels = Enumerable.Repeat(-120f, 400)
            .Concat(Enumerable.Repeat(-18f, 600))
            .ToArray();
        var envelope = new Envelope(levels, CutRefiner.Window);

        double quiet = envelope.QuietLevel();

        Assert.True(quiet <= -36, $"quiet level {quiet} rose too close to speech");
        Assert.True(quiet >= -70, $"quiet level {quiet} was too low");
    }

    [Fact]
    public void QuietLevel_handles_fast_talkers_with_few_pauses()
    {
        var levels = Enumerable.Repeat(-60f, 50)
            .Concat(Enumerable.Repeat(-16f, 950))
            .ToArray();
        var envelope = new Envelope(levels, CutRefiner.Window);

        double quiet = envelope.QuietLevel();

        Assert.InRange(quiet, -55, -34);
    }

    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);
}
