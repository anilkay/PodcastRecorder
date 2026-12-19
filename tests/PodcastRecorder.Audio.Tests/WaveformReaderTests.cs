using PodcastRecorder.Audio.Editing;

namespace PodcastRecorder.Audio.Tests;

public sealed class WaveformReaderTests
{
    [Fact]
    public async Task Peaks_follow_the_level_of_the_audio()
    {
        using var source = Synth.Silence(1).Then(Synth.Tone(1, 440, level: 0.5)).WriteTemp();

        var waveform = await WaveformReader.LoadAsync(source.Path, buckets: 100);

        Assert.Equal(2, waveform.Length.TotalSeconds, 1);
        Assert.Equal(100, waveform.Peaks.Count);
        Assert.True(waveform.Peaks.Take(40).Max() < 0.01f);
        Assert.True(waveform.Peaks.Skip(60).Max() > 0.4f);
    }

    [Fact]
    public async Task Peaks_are_scaled_between_silence_and_full_scale()
    {
        using var quiet = Synth.Tone(1, 440, level: 0.1).WriteTemp();
        using var loud = Synth.Tone(1, 440, level: 0.8).WriteTemp();

        var quietWave = await WaveformReader.LoadAsync(quiet.Path, buckets: 20);
        var loudWave = await WaveformReader.LoadAsync(loud.Path, buckets: 20);

        Assert.All(quietWave.Peaks, p => Assert.InRange(p, 0.05f, 0.2f));
        Assert.All(loudWave.Peaks, p => Assert.InRange(p, 0.7f, 0.9f));
    }
}
