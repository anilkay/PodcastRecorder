using NAudio.Wave;
using PodcastRecorder.Audio.Editing;
using PodcastRecorder.Audio.Recording;

namespace PodcastRecorder.Audio.Tests;

public class BreathDetectorTests
{
    private static Synth Room(double seconds) => Synth.Noise(seconds, -65, seed: 7);

    /// <summary>A vowel-like sound: a 140 Hz pitch with falling harmonics, about -20 dBFS.</summary>
    private static Synth Voice(double seconds) => Synth.Harmonics(seconds, 140, 0.12).Mix(Room(seconds));

    /// <summary>Breath-like hiss: noise that swells and fades, about <paramref name="levelDb"/> dBFS at its peak.</summary>
    private static Synth Breath(double seconds, double levelDb = -40) => Synth.Noise(seconds, levelDb, seed: 3).Swell().Mix(Room(seconds));

    private static IReadOnlyList<CutRegion> Detect(Synth audio, IReadOnlyList<TimeRange>? words = null) =>
        BreathDetector.Detect(audio.Provider(), words);

    [Fact]
    public void A_breath_between_two_phrases_is_found()
    {
        var audio = Voice(1.5).Then(Room(0.25)).Then(Breath(0.4)).Then(Room(0.15)).Then(Voice(1.5));

        var breath = Assert.Single(Detect(audio));

        Assert.Equal(CutKind.Breath, breath.Kind);
        // The swell's faint edges sink into the room noise, so the run is a little shorter than 0.4 s.
        Assert.InRange(breath.Start.TotalSeconds, 1.72, 1.85);
        Assert.InRange(breath.End.TotalSeconds, 2.05, 2.18);
        Assert.Equal(TimeSpan.Zero, breath.Pause);
    }

    [Fact]
    public void A_quick_breath_between_two_words_gets_a_pause_if_it_were_cut()
    {
        var audio = Voice(1.5).Then(Room(1)).Then(Voice(1)).Then(Breath(0.4)).Then(Voice(1.5));

        var breath = Assert.Single(Detect(audio));

        Assert.InRange(breath.Start.TotalSeconds, 3.5, 3.6);
        Assert.InRange(breath.End.TotalSeconds, 3.8, 3.9);
        Assert.True(breath.Pause > TimeSpan.Zero);
        Assert.True(breath.Pause <= CutRefiner.AddedPause);
    }

    [Fact]
    public void An_inhale_after_a_pause_needs_no_added_pause()
    {
        var audio = Voice(1.5).Then(Room(0.3)).Then(Breath(0.35)).Then(Voice(1.5));

        var breath = Assert.Single(Detect(audio));

        Assert.Equal(TimeSpan.Zero, breath.Pause);
    }

    [Fact]
    public void A_hissing_consonant_inside_a_word_is_not_a_breath()
    {
        // "s" between two vowels: noisy, but with speech right against both sides and louder than a breath.
        var audio = Voice(1).Then(Synth.Noise(0.14, -30, seed: 5)).Then(Voice(1)).Then(Room(0.5)).Then(Voice(1));

        Assert.Empty(Detect(audio));
    }

    [Fact]
    public void Room_noise_and_speech_alone_hold_no_breaths()
    {
        var audio = Voice(1).Then(Room(1.5)).Then(Voice(1)).Then(Room(0.3)).Then(Voice(1));

        Assert.Empty(Detect(audio));
    }

    [Fact]
    public void Without_speech_to_compare_with_nothing_is_called_a_breath()
    {
        Assert.Empty(Detect(Room(1).Then(Breath(0.4)).Then(Room(1))));
    }

    [Fact]
    public void A_breath_the_transcript_counts_as_part_of_a_word_is_left_alone()
    {
        var audio = Voice(1.5).Then(Room(0.25)).Then(Breath(0.4)).Then(Room(0.15)).Then(Voice(1.5));
        TimeRange[] words = [new(TimeSpan.FromSeconds(1.6), TimeSpan.FromSeconds(2.4))];

        Assert.Empty(Detect(audio, words));
    }

    [Fact]
    public void Breaths_inside_other_cuts_are_dropped()
    {
        var breath = new CutRegion(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2.4), CutKind.Breath);
        var silence = new CutRegion(TimeSpan.FromSeconds(1.9), TimeSpan.FromSeconds(3), CutKind.Silence);
        var elsewhere = new CutRegion(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(6), CutKind.Silence);

        Assert.Empty(BreathDetector.WithoutOverlaps([breath], [silence]));
        Assert.Single(BreathDetector.WithoutOverlaps([breath], [elsewhere]));
    }

    [Fact]
    public void Reduced_breaths_are_not_cuts_but_cut_ones_are()
    {
        var length = TimeSpan.FromSeconds(10);
        var found = new CutRegion(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2.4), CutKind.Breath, Pause: TimeSpan.FromSeconds(0.1));

        var reduced = BreathDetector.Apply(found, BreathAction.Reduce, -15);
        var cut = BreathDetector.Apply(found, BreathAction.Cut);
        var off = BreathDetector.Apply(found, BreathAction.Off);

        Assert.Empty(CutList.Merge([reduced], length));
        Assert.Equal(TimeSpan.Zero, CutList.TotalRemoved([reduced], length));
        Assert.Equal([new GainRange(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2.4), -15)], CutList.Reductions([reduced], length));
        Assert.Equal(0.3, CutList.TotalRemoved([cut], length).TotalSeconds, 6);
        Assert.Empty(CutList.Reductions([cut], length));
        Assert.Empty(CutList.Merge([off], length));
        Assert.Empty(CutList.Reductions([off], length));
    }
}

public class BreathExportTests
{
    private static readonly int Rate = AudioFormat.SampleRate;

    [Fact]
    public async Task A_reduced_breath_is_quieter_by_the_gain_and_the_rest_is_untouched()
    {
        var audio = Synth.Tone(1, 220, 0.3).Then(Synth.Noise(1, -30, seed: 3)).Then(Synth.Tone(1, 220, 0.3));
        using var source = audio.WriteTemp();
        using var output = new TempFile(".wav");
        var regions = new[] { new CutRegion(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), CutKind.Breath, GainDb: -15) };

        await EditExporter.ExportAsync([new EditTrack(source.Path, new RecordingTarget(output.Path, new WavEncoder(floatingPoint: true)))], regions);

        var edited = Read(output.Path);
        Assert.Equal(audio.Samples.Length, edited.Length);
        // Inside, away from the ramps: 15 dB down.
        Assert.Equal(-15, Db(edited, 1.1, 1.9) - Db(audio.Samples, 1.1, 1.9), 0.2);
        // Outside: sample for sample the same.
        for (int f = 0; f < Rate; f += 97) Assert.Equal(audio.Samples[f * 2], edited[f * 2], 5);
        for (int f = 2 * Rate; f < 3 * Rate; f += 97) Assert.Equal(audio.Samples[f * 2], edited[f * 2], 5);
    }

    [Fact]
    public void The_gain_ramps_smoothly_at_the_edges()
    {
        Assert.Equal(1f, ReducedFile.Gain(0, 1000, 100, 0.1f), 2);
        Assert.Equal(0.1f, ReducedFile.Gain(500, 1000, 100, 0.1f), 5);
        Assert.Equal(1f, ReducedFile.Gain(999, 1000, 100, 0.1f), 2);
        float previous = 1;
        for (int k = 0; k <= 100; k++)
        {
            float g = ReducedFile.Gain(k, 1000, 100, 0.1f);
            Assert.True(g <= previous + 1e-6f);
            previous = g;
        }
    }

    [Fact]
    public void The_preview_of_a_reduced_breath_keeps_its_length_and_turns_it_down()
    {
        var audio = Synth.Tone(3, 220, 0.3).Then(Synth.Noise(1, -30, seed: 3)).Then(Synth.Tone(3, 220, 0.3));
        using var source = audio.WriteTemp();
        var range = new TimeRange(TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(4));

        var original = EditPreview.Render(source.Path, range, withCut: false);
        var reduced = EditPreview.Render(source.Path, range, withCut: true, gainDb: -15);

        Assert.Equal(original.Length, reduced.Length);
        // The clip starts 2 s before the breath.
        Assert.Equal(-15, Db(reduced, 2.1, 2.9) - Db(original, 2.1, 2.9), 0.2);
        Assert.Equal(Db(original, 0.2, 1.8), Db(reduced, 0.2, 1.8), 3);
    }

    private static double Db(float[] samples, double from, double to)
    {
        double sum = 0;
        int a = (int)(from * Rate), b = (int)(to * Rate);
        for (int f = a; f < b; f++) sum += samples[f * 2] * samples[f * 2];
        return 10 * Math.Log10(sum / (b - a));
    }

    private static float[] Read(string path)
    {
        using var reader = new WaveFileReader(path);
        var samples = new float[reader.SampleCount * reader.WaveFormat.Channels];
        int read = reader.ToSampleProvider().Read(samples, 0, samples.Length);
        return samples[..read];
    }
}
