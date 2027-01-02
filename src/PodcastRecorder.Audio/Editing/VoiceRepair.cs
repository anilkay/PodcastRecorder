using NAudio.Dsp;
using NAudio.Wave;
using PodcastRecorder.Audio.Sources;

namespace PodcastRecorder.Audio.Editing;

/// <summary>
/// What <see cref="VoiceRepair"/> heard wrong in a recording made with a poor microphone, and
/// what the automatic edit does about it. Everything is off when nothing was found.
/// </summary>
public sealed record RepairPlan
{
    public static RepairPlan None { get; } = new();

    /// <summary>Mains hum at 50 or 60 Hz; null when there is none.</summary>
    public double? HumHz { get; init; }

    /// <summary>How many multiples of <see cref="HumHz"/> are notched out (1 = only the hum itself).</summary>
    public int HumHarmonics { get; init; }

    /// <summary>Rumble under the voice (traffic, air conditioning, desk knocks): cut below <see cref="VoiceRepair.RumbleHz"/>.</summary>
    public bool RemoveRumble { get; init; }

    /// <summary>Boomy, boxy lower mids are turned down by this much (0 or negative, in dB).</summary>
    public double MudCutDb { get; init; }

    /// <summary>A muffled voice gets this much more treble (0 or positive, in dB).</summary>
    public double BrightenDb { get; init; }

    /// <summary>The background noise is loud next to the speech: the noise reduction is worth turning on.</summary>
    public bool NoisyBackground { get; init; }

    /// <summary>The recording was clipped (the microphone gain was too high); that cannot be undone.</summary>
    public bool Clipped { get; init; }

    /// <summary>The voice only reaches up to a telephone's range (a Bluetooth headset): treble cannot be brought back.</summary>
    public bool Narrowband { get; init; }

    public double NoiseFloorDb { get; init; } = double.NegativeInfinity;

    public double SpeechDb { get; init; } = double.NegativeInfinity;

    /// <summary>Measured: treble (4.3–8 kHz) against the core of the voice (0.5–3 kHz), in dB.</summary>
    public double TiltDb { get; init; }

    /// <summary>Measured: lower mids (150–500 Hz) against the core of the voice, in dB.</summary>
    public double MudDb { get; init; }

    /// <summary>Measured: everything under 70 Hz against the core of the voice, in dB.</summary>
    public double RumbleDb { get; init; }

    /// <summary>Filters that go before the noise reduction: hum and rumble would only confuse it.</summary>
    internal IReadOnlyList<BiquadCoefficients> PreStages()
    {
        var stages = new List<BiquadCoefficients>();
        if (RemoveRumble)
        {
            // Fourth-order Butterworth.
            stages.Add(BiquadCoefficients.HighPass(VoiceRepair.RumbleHz, 0.5412));
            stages.Add(BiquadCoefficients.HighPass(VoiceRepair.RumbleHz, 1.3066));
        }

        if (HumHz is { } hum)
        {
            for (int h = 1; h <= HumHarmonics; h++) stages.Add(BiquadCoefficients.Notch(hum * h, VoiceRepair.NotchQ));
        }

        return stages;
    }

    /// <summary>Tone corrections that go after the noise reduction, so it does not see raised hiss.</summary>
    internal IReadOnlyList<BiquadCoefficients> PostStages()
    {
        var stages = new List<BiquadCoefficients>();
        if (MudCutDb < 0) stages.Add(BiquadCoefficients.Peak(VoiceRepair.MudHz, 0.9, MudCutDb));
        if (BrightenDb > 0) stages.Add(BiquadCoefficients.HighShelf(VoiceRepair.ShelfHz, BrightenDb));
        return stages;
    }

    public bool ChangesTone => HumHz is not null || RemoveRumble || MudCutDb < 0 || BrightenDb > 0;
}

/// <summary>
/// Listens to a whole recording and works out which of the usual faults of a poor microphone it
/// has: mains hum, rumble, a boomy or muffled tone, loud background noise, clipping. It measures
/// the long-term spectrum of the speech and of the pauses (0.34 s blocks, 2.9 Hz resolution), so
/// only faults that are really there are fixed, and by no more than they need.
/// </summary>
public static class VoiceRepair
{
    internal const int FftOrder = 14;
    internal const int BlockFrames = 1 << FftOrder;

    public const double RumbleHz = 70;
    public const double MudHz = 300;
    public const double ShelfHz = 3000;
    internal const double NotchQ = 16;

    /// <summary>Treble (4.3–8 kHz) against the core of the voice (0.5–3 kHz) in clear speech, in dB.</summary>
    internal const double TargetTilt = -18;

    /// <summary>Lower mids (150–500 Hz) against the core of the voice in a natural recording, in dB.</summary>
    internal const double TargetMud = 3;

    internal const double MaxBrightenDb = 8;
    internal const double MaxMudCutDb = 6;

    private const double ClipLevel = 0.995;

    /// <summary>43 ms: short enough to fall into the gaps between words, so the noise floor is found without long pauses.</summary>
    private const int ShortFrames = BlockFrames / 8;

    private static readonly int[] Mains = [50, 60];
    private const int Harmonics = 6;

    public static RepairPlan Analyze(string path, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        using var reader = AudioFiles.Open(path);
        var source = FormatConversion.ToMixFormat(reader.ToSampleProvider());
        long total = CutList.ToFrame(reader.TotalTime, AudioFormat.SampleRate);
        return Analyze(source, total, progress, cancellationToken);
    }

    internal static RepairPlan Analyze(ISampleProvider source, long totalFrames, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        int channels = source.WaveFormat.Channels;
        var buffer = new float[BlockFrames * channels];
        // Levels are taken without what lies under the voice: rumble wanders, and would hide the pauses.
        var voiced = new float[buffer.Length];
        var levelFilter = new RepairFilter(source,
            [BiquadCoefficients.HighPass(120, 0.5412), BiquadCoefficients.HighPass(120, 1.3066)]);
        var fft = new Complex[BlockFrames];
        var window = new float[BlockFrames];
        for (int i = 0; i < BlockFrames; i++) window[i] = (float)(0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (BlockFrames - 1)));
        var power = new double[BlockFrames / 2];
        var blocks = new List<Block>();
        var shortLevels = new List<double>();
        int clips = 0, run = 0;
        long done = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = ReadFully(source, buffer);
            int frames = read / channels;
            buffer.AsSpan(0, read).CopyTo(voiced);
            levelFilter.Process(voiced.AsSpan(0, read));
            double sum = 0, shortSum = 0;
            for (int f = 0; f < frames; f++)
            {
                double mono = 0, voice = 0;
                bool clipped = false;
                for (int c = 0; c < channels; c++)
                {
                    float s = buffer[f * channels + c];
                    mono += s;
                    voice += voiced[f * channels + c];
                    clipped |= Math.Abs(s) >= ClipLevel;
                }

                if (clipped) run++;
                else
                {
                    if (run >= 3) clips++;
                    run = 0;
                }

                mono /= channels;
                voice /= channels;
                sum += voice * voice;
                shortSum += voice * voice;
                if ((f + 1) % ShortFrames == 0)
                {
                    shortLevels.Add(Math.Max(-120, 10 * Math.Log10(shortSum / ShortFrames + 1e-20)));
                    shortSum = 0;
                }

                fft[f].X = (float)(mono * window[f]);
                fft[f].Y = 0;
            }

            // A short last piece is too short to say much about the spectrum.
            if (frames < BlockFrames / 2) break;
            for (int f = frames; f < BlockFrames; f++) fft[f] = default;
            FastFourierTransform.FFT(true, FftOrder, fft);
            for (int k = 0; k < power.Length; k++) power[k] = (double)fft[k].X * fft[k].X + (double)fft[k].Y * fft[k].Y;
            blocks.Add(Block.Measure(power, 10 * Math.Log10(sum / frames + 1e-20)));

            done += frames;
            if (totalFrames > 0) progress?.Report(Math.Min(1, (double)done / totalFrames));
            if (frames < BlockFrames) break;
        }

        return Decide(blocks, shortLevels, clips);
    }

    private static RepairPlan Decide(List<Block> blocks, List<double> shortLevels, int clips)
    {
        // Blocks of digital silence (a muted start, a gated pause) count as pauses without noise.
        var heard = blocks.Select(b => b.LevelDb > -120 ? b : b with { LevelDb = -120 }).ToList();
        if (heard.Count(b => b.LevelDb > -90) < 4) return RepairPlan.None with { Clipped = clips >= 3 };

        var levels = heard.Select(b => b.LevelDb).Order().ToArray();
        double noise = Percentile(levels, 0.10);
        double speech = Percentile(levels, 0.90);
        double snr = speech - noise;
        var speaking = heard.Where(b => b.LevelDb >= speech - 12).ToList();

        // Room noise holds still; the quiet moments of music or of someone talking without a break
        // do not. Only a steady floor is taken for noise, and only blocks down at it for pauses.
        var shorts = shortLevels.Order().ToArray();
        double floor = Percentile(shorts, 0.10);
        bool steady = floor - Percentile(shorts, 0.02) < 3;
        List<Block> pauses = steady && snr >= 3 && noise - floor < 6 ? heard.Where(b => b.LevelDb <= noise + 4).ToList() : [];

        var speechBands = Bands.Average(speaking);
        var pauseBands = Bands.Average(pauses);
        // The voice alone: what the speech blocks have over the pauses.
        double mid = Math.Max(speechBands.Mid - pauseBands.Mid, speechBands.Mid * 0.01);
        double low = Math.Max(speechBands.Low - pauseBands.Low, 0);
        double high = Math.Max(speechBands.High - pauseBands.High, 0);

        double tilt = Db(high / mid);
        double mud = Db(low / mid);
        double rumble = Db(pauseBands.Rumble / speechBands.Mid);

        var (humHz, humCount) = pauses.Count >= 3 ? FindHum(pauses, speechBands.Total) : (null, 0);

        // A telephone-band voice (a Bluetooth headset) stops dead at 4 kHz; a muffled one only slopes away.
        double edge = Math.Max(speechBands.Edge - pauseBands.Edge, 0);
        bool narrowband = tilt < TargetTilt - 4 && Db(high / Math.Max(edge, 1e-30)) < -30;
        double brighten = !narrowband && tilt < TargetTilt - 4 ? Math.Min(MaxBrightenDb, TargetTilt - tilt) : 0;
        double mudCut = mud > TargetMud + 2 ? -Math.Min(MaxMudCutDb, mud - TargetMud) : 0;

        return new RepairPlan
        {
            HumHz = humHz,
            HumHarmonics = humCount,
            RemoveRumble = rumble > -30,
            MudCutDb = Math.Round(mudCut, 1),
            BrightenDb = Math.Round(brighten, 1),
            // Measured without the hum, which the notches take care of.
            NoisyBackground = pauses.Count > 0
                ? Db(speechBands.Broad / Math.Max(pauseBands.Broad, 1e-30)) < 30
                : steady && snr >= 3 && speech - floor < 30,
            Clipped = clips >= 3,
            Narrowband = narrowband,
            NoiseFloorDb = floor,
            SpeechDb = speech,
            TiltDb = tilt,
            MudDb = mud,
            RumbleDb = rumble,
        };
    }

    /// <summary>The mains frequency that stands out in the pauses, and how many of its multiples do.</summary>
    private static (double? Hz, int Count) FindHum(List<Block> pauses, double speechTotal)
    {
        double? best = null;
        int bestCount = 0;
        double bestProminence = 0;
        for (int m = 0; m < Mains.Length; m++)
        {
            double strongest = 0, humPower = 0;
            int count = 0;
            for (int h = 0; h < Harmonics; h++)
            {
                double peak = pauses.Average(b => b.HumPeak[m * Harmonics + h]);
                double around = pauses.Average(b => b.HumAround[m * Harmonics + h]);
                double prominence = Db(peak / Math.Max(around, 1e-30));
                if (prominence >= 6) count = h + 1;
                strongest = Math.Max(strongest, prominence);
                humPower += peak;
            }

            // Stands out, and is loud enough to be heard next to the speech (no more than 65 dB under it).
            if (strongest >= 10 && strongest > bestProminence && Db(humPower / speechTotal) > -65)
            {
                best = Mains[m];
                bestCount = Math.Max(1, count);
                bestProminence = strongest;
            }
        }

        return (best, bestCount);
    }

    private static double Db(double ratio) => 10 * Math.Log10(Math.Max(ratio, 1e-30));

    private static double Percentile(double[] sorted, double p) => sorted[(int)Math.Clamp(Math.Round(p * (sorted.Length - 1)), 0, sorted.Length - 1)];

    private static int ReadFully(ISampleProvider source, float[] buffer)
    {
        int total = 0;
        while (total < buffer.Length)
        {
            int read = source.Read(buffer, total, buffer.Length - total);
            if (read <= 0) break;
            total += read;
        }

        return total;
    }

    private static bool NearMains(double hz)
    {
        foreach (int mains in Mains)
        {
            double h = Math.Round(hz / mains);
            if (h is >= 1 and <= Harmonics && Math.Abs(hz - h * mains) < 4 * (double)AudioFormat.SampleRate / BlockFrames) return true;
        }

        return false;
    }

    private readonly record struct Bands(double Rumble, double Low, double Mid, double Edge, double High, double Total, double Broad)
    {
        public static Bands Average(List<Block> blocks) => blocks.Count == 0
            ? default
            : new(blocks.Average(b => b.Bands.Rumble), blocks.Average(b => b.Bands.Low), blocks.Average(b => b.Bands.Mid),
                blocks.Average(b => b.Bands.Edge), blocks.Average(b => b.Bands.High), blocks.Average(b => b.Bands.Total), blocks.Average(b => b.Bands.Broad));
    }

    /// <summary>What is kept of one 0.34 s block: its level, its band powers and the power at and around each mains multiple.</summary>
    private sealed record Block(double LevelDb, Bands Bands, double[] HumPeak, double[] HumAround)
    {
        private const double BinHz = (double)AudioFormat.SampleRate / BlockFrames;

        public static Block Measure(double[] power, double levelDb)
        {
            var peak = new double[Mains.Length * Harmonics];
            var around = new double[Mains.Length * Harmonics];
            for (int m = 0; m < Mains.Length; m++)
            {
                for (int h = 0; h < Harmonics; h++)
                {
                    int centre = (int)Math.Round(Mains[m] * (h + 1) / BinHz);
                    double p = 0;
                    for (int k = centre - 1; k <= centre + 1; k++) p = Math.Max(p, power[k]);
                    double a = 0;
                    for (int d = 5; d <= 10; d++) a += power[centre - d] + power[centre + d];
                    peak[m * Harmonics + h] = p;
                    around[m * Harmonics + h] = a / 12;
                }
            }

            var bands = new Bands(
                SumExceptMains(power, 20, 70),
                Sum(power, 150, 500),
                Sum(power, 500, 3000),
                Sum(power, 3000, 3700),
                Sum(power, 4300, 8000),
                Sum(power, 70, 8000),
                SumExceptMains(power, 70, 8000));
            return new Block(levelDb, bands, peak, around);
        }

        private static double Sum(double[] power, double fromHz, double toHz)
        {
            double sum = 0;
            for (int k = (int)(fromHz / BinHz); k < (int)(toHz / BinHz); k++) sum += power[k];
            return sum;
        }

        /// <summary>The power without the hum and its multiples, which have their own notches.</summary>
        private static double SumExceptMains(double[] power, double fromHz, double toHz)
        {
            double sum = 0;
            for (int k = (int)(fromHz / BinHz); k < (int)(toHz / BinHz); k++)
            {
                if (NearMains(k * BinHz)) continue;
                sum += power[k];
            }

            return sum;
        }
    }
}
