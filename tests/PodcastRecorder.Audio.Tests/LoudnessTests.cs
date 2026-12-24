using PodcastRecorder.Audio.Mixing;

namespace PodcastRecorder.Audio.Tests;

public class LoudnessTests
{
    [Theory]
    [InlineData(-23.0)]
    [InlineData(-33.0)]
    public void Stereo_1kHz_sine_reads_its_level_in_LUFS(double dbfs)
    {
        // EBU Tech 3341 test cases 1 and 2.
        var meter = new LoudnessMeter();
        meter.Process(StereoSine(1000, dbfs, seconds: 20), integrate: true);

        Assert.Equal(dbfs, meter.MomentaryLufs, 1);
        Assert.Equal(dbfs, meter.ShortTermLufs, 1);
        Assert.Equal(dbfs, meter.IntegratedLufs, 1);
    }

    [Fact]
    public void Integrated_value_gates_out_quiet_passages()
    {
        // EBU Tech 3341 test case 3: -36, -23, -36 dBFS for 10, 60, 10 s reads -23 LUFS.
        var meter = new LoudnessMeter();
        meter.Process(StereoSine(1000, -36, 10), integrate: true);
        meter.Process(StereoSine(1000, -23, 60), integrate: true);
        meter.Process(StereoSine(1000, -36, 10), integrate: true);

        Assert.Equal(-23.0, meter.IntegratedLufs, 1);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Histogram_gating_gives_the_same_value_as_gating_every_block(int seed)
    {
        // Levels spread over and around both gates, many of them close to the relative gate.
        var random = new Random(seed);
        var histogram = new LoudnessMeter.GatingHistogram();
        var blocks = new List<double>();
        for (int i = 0; i < 5000; i++)
        {
            double lufs = i % 3 == 0 ? -80 + random.NextDouble() * 85 : -32 + random.NextDouble() * 4;
            double energy = Math.Pow(10, (lufs + 0.691) / 10);
            histogram.Add(energy);
            blocks.Add(energy);
        }

        // The old block-by-block integration.
        static double ToLufs(double e) => e <= 0 ? double.NegativeInfinity : -0.691 + 10 * Math.Log10(e);
        var aboveAbsolute = blocks.Where(e => ToLufs(e) > -70).ToList();
        double threshold = ToLufs(aboveAbsolute.Average()) - 10;
        double expected = ToLufs(aboveAbsolute.Where(e => ToLufs(e) > threshold).Average());

        Assert.Equal(expected, histogram.Integrated(), 9);
    }

    [Fact]
    public void Integrated_value_stays_cheap_after_an_hour_away_from_the_gate()
    {
        var meter = new LoudnessMeter();
        var hour = StereoSine(1000, -20, seconds: 60);
        for (int minute = 0; minute < 60; minute++) meter.Process(hour, integrate: true);

        var watch = System.Diagnostics.Stopwatch.StartNew();
        double lufs = 0;
        for (int i = 0; i < 100; i++) lufs = meter.IntegratedLufs;
        watch.Stop();

        Assert.Equal(-20, lufs, 1);
        // 36 000 gating blocks: reading went through all of them on every call before.
        Assert.True(watch.ElapsedMilliseconds < 200, $"100 reads took {watch.ElapsedMilliseconds} ms");
    }

    [Fact]
    public void Measuring_does_not_wait_while_the_integrated_value_is_read()
    {
        var meter = new LoudnessMeter();
        var reference = new LoudnessMeter();
        var second = StereoSine(1000, -20, seconds: 1);
        using var holding = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var reader = new Thread(() =>
        {
            lock (meter.IntegratedGate)
            {
                holding.Set();
                release.Wait();
            }
        });
        reader.Start();
        Assert.True(holding.Wait(TimeSpan.FromSeconds(5)));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 3; i++) meter.Process(second, integrate: true);
        watch.Stop();
        release.Set();
        reader.Join();
        for (int i = 0; i < 3; i++) reference.Process(second, integrate: true);

        // The blocks measured while the read held on were kept, not lost or waited for.
        Assert.True(watch.ElapsedMilliseconds < 1000, $"measuring took {watch.ElapsedMilliseconds} ms");
        Assert.Equal(reference.IntegratedLufs, meter.IntegratedLufs, 9);
    }

    [Fact]
    public void A_reset_while_blocks_wait_drops_them_too()
    {
        var meter = new LoudnessMeter();
        using var holding = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var reader = new Thread(() =>
        {
            lock (meter.IntegratedGate)
            {
                holding.Set();
                release.Wait();
            }
        });
        reader.Start();
        Assert.True(holding.Wait(TimeSpan.FromSeconds(5)));
        meter.Process(StereoSine(1000, -20, seconds: 2), integrate: true);
        release.Set();
        reader.Join();

        meter.ResetIntegrated();

        Assert.Equal(double.NegativeInfinity, meter.IntegratedLufs);
    }

    [Fact]
    public void Only_integrated_audio_counts_and_reset_clears_it()
    {
        var meter = new LoudnessMeter();
        meter.Process(StereoSine(1000, -23, 5), integrate: false);
        Assert.Equal(double.NegativeInfinity, meter.IntegratedLufs);

        meter.Process(StereoSine(1000, -23, 5), integrate: true);
        meter.ResetIntegrated();
        Assert.Equal(double.NegativeInfinity, meter.IntegratedLufs);
    }

    [Fact]
    public void Limiter_keeps_peaks_under_the_ceiling()
    {
        var limiter = new Limiter { CeilingDb = -1 };
        var samples = StereoSine(200, 6, seconds: 1);

        limiter.Process(samples, 2);

        float ceiling = (float)Math.Pow(10, -1 / 20.0);
        Assert.All(samples, s => Assert.True(Math.Abs(s) <= ceiling + 1e-6f));
        Assert.True(limiter.ReadAndResetReductionDb() < -6);
    }

    [Fact]
    public void Limiter_leaves_quiet_audio_untouched()
    {
        var limiter = new Limiter();
        var samples = StereoSine(200, -6, seconds: 1);
        var original = (float[])samples.Clone();

        limiter.Process(samples, 2);

        Assert.Equal(original, samples);
        Assert.Equal(0, limiter.ReadAndResetReductionDb());
    }

    private static float[] StereoSine(double hz, double dbfs, double seconds)
    {
        int frames = (int)(seconds * AudioFormat.SampleRate);
        double amplitude = Math.Pow(10, dbfs / 20);
        var samples = new float[frames * 2];
        for (int i = 0; i < frames; i++)
        {
            float value = (float)(amplitude * Math.Sin(2 * Math.PI * hz * i / AudioFormat.SampleRate));
            samples[i * 2] = value;
            samples[i * 2 + 1] = value;
        }

        return samples;
    }
}
