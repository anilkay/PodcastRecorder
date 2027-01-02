using System.Runtime.InteropServices;
using NAudio.Wave;
using PodcastRecorder.Audio.Denoising;
using PodcastRecorder.Audio.Masking;
using PodcastRecorder.Audio.Mixing;
using PodcastRecorder.Audio.Recording;
using PodcastRecorder.Audio.Sources;

namespace PodcastRecorder.Audio.Editing;

/// <summary>What the automatic edit does to a recording besides the cuts.</summary>
public sealed record MasterOptions
{
    /// <summary>Clean the recording with RNNoise.</summary>
    public bool ReduceNoise { get; init; }

    /// <summary>Disguise the voice in the recording (after the noise reduction); null leaves it as it is.</summary>
    public VoiceMaskStyle? Mask { get; init; }

    /// <summary>
    /// Listen for the faults of a poor microphone (hum, rumble, a boomy or muffled tone, loud
    /// background noise) and fix the ones found; loud noise also turns the noise reduction on.
    /// </summary>
    public bool Repair { get; init; }

    /// <summary>Even out the level over time: raise quiet passages, lower loud ones.</summary>
    public bool Level { get; init; }

    /// <summary>Bring the speech to <see cref="TargetLufs"/>.</summary>
    public bool Normalize { get; init; } = true;

    public double TargetLufs { get; init; } = Normalizer.PodcastTargetLufs;

    /// <summary>The limiter holds every peak of the finished file under this level, in dBFS.</summary>
    public double CeilingDb { get; init; } = -1;

    /// <summary>Music played before the recording; its end runs under the first words.</summary>
    public string? IntroPath { get; init; }

    /// <summary>Music played after the recording; it starts under the last words.</summary>
    public string? OutroPath { get; init; }

    /// <summary>How long the music and the speech overlap, at most (and at most half of the music).</summary>
    public TimeSpan Overlap { get; init; } = TimeSpan.FromSeconds(4);

    /// <summary>The music's level under speech, relative to its level alone.</summary>
    public double DuckDb { get; init; } = -14;

    /// <summary>How loud the music alone is, relative to the speech.</summary>
    public double MusicDb { get; init; } = -3;
}

/// <summary>What <see cref="EpisodeMaster"/> wrote.</summary>
/// <param name="MeasuredLufs">Loudness of the speech after the cuts, before the gain.</param>
/// <param name="SpeechStart">Where the recording starts in the file (after the intro).</param>
/// <param name="FinalLufs">Loudness of the speech in the file written.</param>
/// <param name="Repair">What the microphone repair found and fixed; null when it was off.</param>
/// <param name="NoiseReduced">The noise reduction ran, asked for or turned on by the repair.</param>
public sealed record MasterResult(
    string Path, TimeSpan Length, TimeSpan Removed, double MeasuredLufs, double FinalLufs, double GainDb, TimeSpan SpeechStart,
    RepairPlan? Repair = null, bool NoiseReduced = false);

/// <summary>
/// Turns a recording into a file ready to publish, in one go: the cuts are taken out, the noise
/// is reduced, the speech is brought to the podcast loudness with the limiter catching peaks, and
/// intro and outro music are put around it, ducked where they run under the speech. The original
/// is left untouched; its tags and chapters are carried over.
/// </summary>
public static class EpisodeMaster
{
    /// <summary>Added to the name of the finished file: podcast-… .flac → podcast-…_yayin.mp3.</summary>
    public const string Suffix = "_yayin";

    private const int BlockFrames = 8192;

    /// <summary>The music moves between its full and its ducked level over this long.</summary>
    private static readonly TimeSpan DuckFade = TimeSpan.FromSeconds(0.6);

    public static Task<MasterResult> ExportAsync(
        string sourcePath, RecordingTarget output, IEnumerable<CutRegion> regions, MasterOptions options,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        var list = regions.ToList();
        return Task.Run(() => Export(sourcePath, output, list, options, progress, cancellationToken), cancellationToken);
    }

    private static MasterResult Export(
        string sourcePath, RecordingTarget output, List<CutRegion> regions, MasterOptions options,
        IProgress<double>? progress, CancellationToken cancellationToken)
    {
        if (string.Equals(Path.GetFullPath(sourcePath), Path.GetFullPath(output.Path), StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException(Texts.Get("Edit_WouldOverwrite"));
        }

        // The cut speech goes to a temporary file first: its loudness is only known at its end.
        // Raw samples rather than a WAV, which cannot hold more than 4 GB (about three hours).
        var speechPath = Path.Combine(Path.GetTempPath(), $"podcastrecorder-kurgu-{Guid.NewGuid():N}.raw");
        try
        {
            var repair = options.Repair
                ? VoiceRepair.Analyze(sourcePath, progress is null ? null : new Scaled(progress, 0, 0.1), cancellationToken)
                : null;
            bool reduceNoise = options.ReduceNoise || (repair is { NoisyBackground: true } && NoiseSuppressor.IsAvailable);
            double renderStart = repair is null ? 0 : 0.1;
            IReadOnlyList<TimeRange> cuts;
            TimeSpan sourceLength;
            long speechFrames;
            var meter = new LoudnessMeter();
            var levels = new VoiceLeveler.Analyzer();
            using (var reader = AudioFiles.Open(sourcePath))
            using (var writer = File.Create(speechPath))
            {
                sourceLength = reader.TotalTime;
                cuts = CutList.Merge(regions, sourceLength, joinGap: EditExporter.DefaultCrossfade);
                var source = FormatConversion.ToMixFormat(reader.ToSampleProvider());
                var reductions = CutList.Reductions(regions, sourceLength);
                source = EditChain.Apply(source, reductions, reduceNoise, options.Mask, out var owned, repair);
                using var _ = owned;
                long total = CutList.ToFrame(sourceLength, AudioFormat.SampleRate);
                var part = progress is null ? null : new Scaled(progress, renderStart, 0.55 - renderStart);
                speechFrames = CutRenderer.Render(source, cuts, EditExporter.DefaultCrossfade, total, (samples, offset, count) =>
                {
                    meter.Process(samples.AsSpan(offset, count), integrate: true);
                    levels.Add(samples.AsSpan(offset, count));
                    writer.Write(MemoryMarshal.AsBytes(samples.AsSpan(offset, count)));
                }, part, cancellationToken);
            }

            double measured = meter.IntegratedLufs;
            var leveler = options.Level ? levels.Build() : null;
            // Levelling moves the loudness, so the gain to the target is worked out after it.
            double levelled = leveler is null ? measured : Measure(speechPath, leveler, cancellationToken);
            double gainDb = options.Normalize ? Normalizer.GainFor(levelled, options.TargetLufs) : 0;
            // Music sits a little under the speech, wherever the speech ends up.
            double speechLufs = double.IsFinite(levelled) ? levelled + gainDb : options.TargetLufs;
            var intro = Music.Load(options.IntroPath, speechLufs + options.MusicDb, cancellationToken);
            var outro = Music.Load(options.OutroPath, speechLufs + options.MusicDb, cancellationToken);

            var plan = Timeline.Plan(speechFrames, intro?.Frames ?? 0, outro?.Frames ?? 0, options.Overlap, DuckFade);
            try
            {
                using var speech = new RawSamples(speechPath);
                using var encoder = output.Encoder;
                try
                {
                    encoder.Open(output.Path, AudioFormat.Mix);
                    Mix(new MixInputs(speech, leveler, intro, outro), plan, new MixLevels(gainDb, options.DuckDb, options.CeilingDb), encoder,
                        progress is null ? null : new Scaled(progress, 0.55, 0.45), cancellationToken);
                }
                catch
                {
                    encoder.Cancel();
                    throw;
                }
            }
            catch
            {
                EditExporter.TryDelete(output.Path);
                throw;
            }

            var speechStart = AudioFormat.FramesToTime(plan.SpeechStart);
            EditExporter.CopyTags(sourcePath, output.Path);
            EditExporter.CopyChapters(sourcePath, output.Path, cuts, speechStart);
            var removed = cuts.Aggregate(TimeSpan.Zero, (sum, c) => sum + c.Removed);
            return new MasterResult(output.Path, AudioFormat.FramesToTime(plan.Total), removed, measured, levelled + gainDb, gainDb, speechStart,
                repair, reduceNoise);
        }
        finally
        {
            EditExporter.TryDelete(speechPath);
        }
    }

    /// <summary>The loudness of the cut speech once <paramref name="leveler"/> has been applied.</summary>
    private static double Measure(string speechPath, VoiceLeveler leveler, CancellationToken cancellationToken)
    {
        using var source = new RawSamples(speechPath);
        var meter = new LoudnessMeter();
        var buffer = new float[BlockFrames * AudioFormat.Channels];
        long frame = 0;
        int read;
        while ((read = ReadFully(source, buffer, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            leveler.Apply(buffer.AsSpan(0, read), frame);
            meter.Process(buffer.AsSpan(0, read), integrate: true);
            frame += read / AudioFormat.Channels;
        }

        return meter.IntegratedLufs;
    }

    private sealed record MixInputs(ISampleProvider Speech, VoiceLeveler? Leveler, Music? Intro, Music? Outro);

    private sealed record MixLevels(double GainDb, double DuckDb, double CeilingDb);

    private static void Mix(
        MixInputs inputs, Timeline plan, MixLevels levels, IAudioEncoder encoder,
        IProgress<double>? progress, CancellationToken cancellationToken)
    {
        const int channels = AudioFormat.Channels;
        var limiter = new Limiter { CeilingDb = levels.CeilingDb };
        var mixer = new BlockMixer(inputs, plan, levels);
        var block = new float[BlockFrames * channels];
        var voice = new float[BlockFrames * channels];

        for (long position = 0; position < plan.Total; position += BlockFrames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int frames = (int)Math.Min(BlockFrames, plan.Total - position);
            var mixed = block.AsSpan(0, frames * channels);
            mixed.Clear();
            mixer.MixBlock(mixed, voice, position, frames);
            limiter.Process(mixed, channels);
            encoder.Write(block, 0, frames * channels);
            progress?.Report((double)(position + frames) / plan.Total);
        }
    }

    private sealed class BlockMixer
    {
        private readonly ISampleProvider _speech;
        private readonly VoiceLeveler? _leveler;
        private readonly Music? _intro;
        private readonly Music? _outro;
        private readonly Timeline _plan;
        private readonly float _gain;
        private readonly float _duck;

        public BlockMixer(MixInputs inputs, Timeline plan, MixLevels levels)
        {
            _speech = inputs.Speech;
            _leveler = inputs.Leveler;
            _intro = inputs.Intro;
            _outro = inputs.Outro;
            _plan = plan;
            _gain = ToGain(levels.GainDb);
            _duck = ToGain(levels.DuckDb);
        }

        public void MixBlock(Span<float> mixed, float[] voice, long position, int frames)
        {
            AddSpeech(mixed, voice, position, frames);
            AddMusic(mixed, position, frames);
        }

        private void AddSpeech(Span<float> mixed, float[] voice, long position, int frames)
        {
            // The speech occupies [SpeechStart, SpeechStart + SpeechFrames).
            long from = Math.Max(position, _plan.SpeechStart);
            long to = Math.Min(position + frames, _plan.SpeechStart + _plan.SpeechFrames);
            if (to <= from) return;
            int want = (int)(to - from) * AudioFormat.Channels;
            int got = ReadFully(_speech, voice, want);
            _leveler?.Apply(voice.AsSpan(0, got), from - _plan.SpeechStart);
            int at = (int)(from - position) * AudioFormat.Channels;
            for (int i = 0; i < got; i++) mixed[at + i] = voice[i] * _gain;
        }

        private void AddMusic(Span<float> mixed, long position, int frames)
        {
            for (int f = 0; f < frames; f++)
            {
                long t = position + f;
                if (_intro is { } intro && t < intro.Frames) AddIntro(mixed, intro, t, f);
                long o = t - _plan.OutroStart;
                if (_outro is { } outro && o >= 0 && o < outro.Frames) AddOutro(mixed, outro, t, o, f);
            }
        }

        private void AddIntro(Span<float> mixed, Music intro, long t, int f)
        {
            float level = _plan.IntroLevel(t, _duck);
            mixed[f * AudioFormat.Channels] += intro.Samples[t * AudioFormat.Channels] * level;
            mixed[f * AudioFormat.Channels + 1] += intro.Samples[t * AudioFormat.Channels + 1] * level;
        }

        private void AddOutro(Span<float> mixed, Music outro, long t, long o, int f)
        {
            float level = _plan.OutroLevel(t, _duck);
            mixed[f * AudioFormat.Channels] += outro.Samples[o * AudioFormat.Channels] * level;
            mixed[f * AudioFormat.Channels + 1] += outro.Samples[o * AudioFormat.Channels + 1] * level;
        }
    }

    private static int ReadFully(ISampleProvider source, float[] buffer, int count)
    {
        int total = 0;
        while (total < count)
        {
            int read = source.Read(buffer, total, count - total);
            if (read <= 0) break;
            total += read;
        }

        return total;
    }

    private static float ToGain(double db) => (float)Math.Pow(10, db / 20);

    /// <summary>
    /// Where everything sits, in frames. The intro plays alone, drops to the ducked level just
    /// before the speech starts and fades out under it; the outro fades in under the last words,
    /// rises once they end and plays to its own end.
    /// </summary>
    internal sealed record Timeline(long SpeechStart, long SpeechFrames, long IntroFrames, long OutroStart, long OutroFrames, long Total, long FadeFrames)
    {
        public long SpeechEnd => SpeechStart + SpeechFrames;

        public static Timeline Plan(long speechFrames, long introFrames, long outroFrames, TimeSpan overlap, TimeSpan duckFade)
        {
            long most = Math.Max(0, CutList.ToFrame(overlap, AudioFormat.SampleRate));
            long introOverlap = Math.Min(Math.Min(most, introFrames / 2), speechFrames / 2);
            long outroOverlap = Math.Min(Math.Min(most, outroFrames / 2), speechFrames / 2);
            long speechStart = introFrames - introOverlap;
            long outroStart = speechStart + speechFrames - outroOverlap;
            long total = Math.Max(speechStart + speechFrames, outroFrames > 0 ? outroStart + outroFrames : 0);
            long fade = Math.Max(1, CutList.ToFrame(duckFade, AudioFormat.SampleRate));
            return new Timeline(speechStart, speechFrames, introFrames, outroStart, outroFrames, total, fade);
        }

        /// <summary>The intro's gain at frame <paramref name="t"/> of the file.</summary>
        public float IntroLevel(long t, float duck)
        {
            if (t >= IntroFrames) return 0f;
            if (t >= SpeechStart)
            {
                // Under the speech: from the ducked level down to nothing.
                long length = IntroFrames - SpeechStart;
                return duck * (1f - (float)(t - SpeechStart) / length);
            }

            long fadeStart = Math.Max(0, SpeechStart - FadeFrames);
            if (t < fadeStart) return 1f;
            return Lerp(1f, duck, (float)(t - fadeStart) / (SpeechStart - fadeStart));
        }

        /// <summary>The outro's gain at frame <paramref name="t"/> of the file.</summary>
        public float OutroLevel(long t, float duck)
        {
            if (t < OutroStart) return 0f;
            if (t < SpeechEnd)
            {
                // Under the speech: up from nothing to the ducked level.
                long length = SpeechEnd - OutroStart;
                return duck * ((float)(t - OutroStart + 1) / length);
            }

            long rise = Math.Min(FadeFrames, Math.Max(1, OutroStart + OutroFrames - SpeechEnd));
            float start = SpeechEnd > OutroStart ? duck : 1f;
            return t - SpeechEnd >= rise ? 1f : Lerp(start, 1f, (float)(t - SpeechEnd) / rise);
        }

        private static float Lerp(float a, float b, float x) => a + (b - a) * Math.Clamp(x, 0f, 1f);
    }

    /// <summary>A piece of music held in memory in the mix format, already at the level it plays at alone.</summary>
    internal sealed class Music(float[] samples)
    {
        /// <summary>Longer files are cut off here; an intro is not meant to be a whole song.</summary>
        public static TimeSpan MaximumLength { get; } = TimeSpan.FromMinutes(5);

        public float[] Samples { get; } = samples;

        public long Frames { get; } = samples.Length / AudioFormat.Channels;

        public static Music? Load(string? path, double targetLufs, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;

            using var reader = AudioFiles.Open(path);
            var source = FormatConversion.ToMixFormat(reader.ToSampleProvider());
            int limit = (int)CutList.ToFrame(MaximumLength, AudioFormat.SampleRate) * AudioFormat.Channels;
            // Sized from the file's own length, so a long piece is not copied again and again as it grows.
            long expected = CutList.ToFrame(reader.TotalTime, AudioFormat.SampleRate) * AudioFormat.Channels;
            var all = new float[(int)Math.Clamp(expected, BlockFrames * AudioFormat.Channels, limit)];
            var meter = new LoudnessMeter();
            int count = 0;
            while (count < limit)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (count == all.Length) Array.Resize(ref all, Math.Min(limit, all.Length * 2));
                int want = all.Length - count;
                int read = source.Read(all, count, want - want % AudioFormat.Channels);
                read -= read % AudioFormat.Channels;
                if (read <= 0) break;
                meter.Process(all.AsSpan(count, read), integrate: true);
                count += read;
            }

            if (count == 0) return null;

            if (count < all.Length) Array.Resize(ref all, count);
            float gain = ToGain(Normalizer.GainFor(meter.IntegratedLufs, targetLufs));
            for (int i = 0; i < all.Length; i++) all[i] *= gain;
            return new Music(all);
        }
    }

    /// <summary>The temporary file of cut speech: interleaved floats in the mix format, nothing else.</summary>
    private sealed class RawSamples(string path) : ISampleProvider, IDisposable
    {
        private readonly FileStream _file = new(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);

        public WaveFormat WaveFormat => AudioFormat.Mix;

        public int Read(float[] buffer, int offset, int count)
        {
            var bytes = MemoryMarshal.AsBytes(buffer.AsSpan(offset, count));
            int total = 0;
            while (total < bytes.Length)
            {
                int read = _file.Read(bytes[total..]);
                if (read == 0) break;
                total += read;
            }

            return total / sizeof(float);
        }

        public void Dispose() => _file.Dispose();
    }

    /// <summary>Maps 0..1 onto a part of the whole job's progress.</summary>
    private sealed class Scaled(IProgress<double> target, double start, double share) : IProgress<double>
    {
        public void Report(double value) => target.Report(start + Math.Clamp(value, 0, 1) * share);
    }
}
