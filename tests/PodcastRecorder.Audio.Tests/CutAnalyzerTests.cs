using PodcastRecorder.Audio.Editing;
using PodcastRecorder.Speech.Editing;

namespace PodcastRecorder.Audio.Tests;

public class CutAnalyzerTests
{
    private static Synth Room(double seconds) => Synth.Noise(seconds, -65, seed: 7);

    /// <summary>A vowel-like sound: a 140 Hz pitch with falling harmonics, about -20 dBFS.</summary>
    private static Synth Voice(double seconds) => Synth.Harmonics(seconds, 140, 0.12).Mix(Room(seconds));

    /// <summary>Breath-like hiss: noise that swells and fades, about <paramref name="levelDb"/> dBFS at its peak.</summary>
    private static Synth Breath(double seconds, double levelDb = -40) => Synth.Noise(seconds, levelDb, seed: 3).Swell().Mix(Room(seconds));

    [Fact]
    public async Task AnalyzeAsync_finds_a_long_silence_without_whisper()
    {
        using var source = Synth.Tone(1).Then(Synth.Silence(2)).Then(Synth.Tone(1)).WriteTemp();
        var options = new CutAnalysisOptions { Silence = new SilenceOptions() };

        var result = await CutAnalyzer.AnalyzeAsync(source.Path, options);

        var region = Assert.Single(result.Regions);
        Assert.Equal(CutKind.Silence, region.Kind);
        Assert.Equal(1.15, region.Start.TotalSeconds, 0.021);
        Assert.Equal(2.85, region.End.TotalSeconds, 0.021);
        Assert.InRange(result.Length.TotalSeconds, 3.9, 4.1);
        Assert.Null(result.WhisperProblem);
    }

    [Fact]
    public async Task AnalyzeAsync_finds_breaths_without_overlapping_other_cuts()
    {
        var audio = Voice(1.5).Then(Room(0.25)).Then(Breath(0.4)).Then(Room(0.15))
            .Then(Voice(1.5)).Then(Room(2.2)).Then(Voice(1.5));
        using var source = audio.WriteTemp();
        var options = new CutAnalysisOptions { Silence = new SilenceOptions(), DetectBreaths = true };

        var result = await CutAnalyzer.AnalyzeAsync(source.Path, options);

        var breaths = result.Regions.Where(r => r.Kind == CutKind.Breath).ToList();
        Assert.NotEmpty(breaths);
        Assert.Contains(result.Regions, r => r.Kind == CutKind.Silence);
        var others = result.Regions.Where(r => r.Kind != CutKind.Breath).ToList();
        Assert.All(breaths, breath => Assert.All(others, other =>
            Assert.Equal(TimeSpan.Zero, CutAnalyzer.Overlap(breath.Start, breath.End, other.Start, other.End))));
    }
}
