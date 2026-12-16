using System.Collections.Concurrent;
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

    [Fact]
    public void AnalyzeAsync_reports_no_progress_after_its_result_on_a_busy_ui_thread()
    {
        var audio = Voice(1.5).Then(Room(0.25)).Then(Breath(0.4)).Then(Room(0.15))
            .Then(Voice(1.5)).Then(Room(2.2)).Then(Voice(1.5));
        using var source = audio.WriteTemp();
        var options = new CutAnalysisOptions { Silence = new SilenceOptions(), DetectBreaths = true };
        var ui = new QueueContext();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(ui);
        bool done = false;
        int late = 0;
        try
        {
            async Task Run()
            {
                // Like the edit view model: its own Progress posts to the UI thread.
                var progress = new Progress<CutAnalysisProgress>(_ => { if (done) late++; });
                await CutAnalyzer.AnalyzeAsync(source.Path, options, progress);
                done = true;
            }

            var task = Run();
            ui.RunUntil(task, busy: TimeSpan.FromMilliseconds(30));
            ui.Drain();
            Assert.Null(task.Exception);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        Assert.Equal(0, late);
    }

    /// <summary>A single-threaded UI queue that is slow to get to each item, like a busy window.</summary>
    private sealed class QueueContext : SynchronizationContext
    {
        private readonly BlockingCollection<(SendOrPostCallback Callback, object? State)> _queue = new();

        public override void Post(SendOrPostCallback d, object? state) => _queue.Add((d, state));

        public void RunUntil(Task task, TimeSpan busy)
        {
            while (!task.IsCompleted)
            {
                if (_queue.TryTake(out var item, 50))
                {
                    Thread.Sleep(busy);
                    item.Callback(item.State);
                }
            }
        }

        public void Drain()
        {
            Thread.Sleep(200);
            while (_queue.TryTake(out var item)) item.Callback(item.State);
        }
    }
}
