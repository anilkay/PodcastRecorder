namespace PodcastRecorder.Audio.Mixing;

/// <summary>
/// Loudness per ITU-R BS.1770-4 / EBU R128: K-weighted, with momentary (400 ms),
/// short-term (3 s) and gated integrated values in LUFS. Podcasts usually aim for -16 LUFS.
/// </summary>
public sealed class LoudnessMeter
{
    private const int SubBlockFrames = AudioFormat.SampleRate / 10;
    private const int MomentarySubBlocks = 4;
    private const int ShortTermSubBlocks = 30;
    private const double AbsoluteGate = -70;
    private const double RelativeGate = -10;
    private const int PendingCapacity = 64;

    private readonly Lock _gate = new();
    private readonly KWeighting[] _filters = [new(), new()];
    private readonly double[] _subBlocks = new double[ShortTermSubBlocks];
    private readonly GatingHistogram _gatingBlocks = new();

    // Guards _gatingBlocks on its own, so working out the integrated value never holds _gate. The
    // audio thread only tries it: while a read holds it, finished blocks wait in _pending (guarded by
    // _gate), tagged with the reset they were measured after. A read first takes them over under
    // _gate, briefly, and never holds both locks at once.
    private readonly Lock _integratedGate = new();
    private readonly (double Energy, int Generation)[] _pending = new (double, int)[PendingCapacity];
    private int _pendingCount;
    private volatile int _generation;
    private int _subBlockCount;
    private double _energy;
    private int _frames;

    public double MomentaryLufs
    {
        get
        {
            lock (_gate) return ToLufs(MeanOfLast(MomentarySubBlocks));
        }
    }

    public double ShortTermLufs
    {
        get
        {
            lock (_gate) return ToLufs(MeanOfLast(ShortTermSubBlocks));
        }
    }

    /// <summary>Integrated loudness of everything measured since <see cref="ResetIntegrated"/>.</summary>
    /// <remarks>
    /// Kept in a histogram of 0.1 LU bins: only blocks within about 0.3 LU of the relative gate are
    /// looked at one by one, so a read is cheap for speech and music, however long the recording,
    /// but grows with the blocks that sit right at the gate (a steady tone, say). The audio thread
    /// never waits for a read: blocks finished meanwhile are added once it is over.
    /// </remarks>
    public double IntegratedLufs
    {
        get
        {
            Span<double> energies = stackalloc double[PendingCapacity];
            Span<int> generations = stackalloc int[PendingCapacity];
            int taken;
            lock (_gate)
            {
                taken = _pendingCount;
                for (int i = 0; i < taken; i++) (energies[i], generations[i]) = _pending[i];
                _pendingCount = 0;
            }

            lock (_integratedGate)
            {
                for (int i = 0; i < taken; i++)
                {
                    if (generations[i] == _generation) _gatingBlocks.Add(energies[i]);
                }

                return _gatingBlocks.Integrated();
            }
        }
    }

    public void ResetIntegrated()
    {
        lock (_integratedGate)
        {
            _generation++;
            _gatingBlocks.Clear();
        }
    }

    /// <summary>For tests: the lock a read of <see cref="IntegratedLufs"/> holds.</summary>
    internal Lock IntegratedGate => _integratedGate;

    /// <param name="integrate">Whether this audio counts towards the integrated value (e.g. only while recording).</param>
    public void Process(ReadOnlySpan<float> samples, bool integrate)
    {
        for (int i = 0; i + 1 < samples.Length; i += 2)
        {
            double left = _filters[0].Process(samples[i]);
            double right = _filters[1].Process(samples[i + 1]);
            _energy += left * left + right * right;

            if (++_frames == SubBlockFrames)
            {
                lock (_gate) CompleteSubBlock(integrate);
            }
        }
    }

    private void CompleteSubBlock(bool integrate)
    {
        _subBlocks[_subBlockCount % ShortTermSubBlocks] = _energy / SubBlockFrames;
        _subBlockCount++;
        _energy = 0;
        _frames = 0;

        // Gating blocks are 400 ms long and start every 100 ms (75% overlap).
        if (integrate && _subBlockCount >= MomentarySubBlocks)
        {
            AddGatingBlock(MeanOfLast(MomentarySubBlocks));
        }
    }

    /// <summary>
    /// Called under _gate: adds the block now, or keeps it until a read has let go. Only if 6 s of
    /// blocks have piled up does it wait (safe: a read never holds _integratedGate and wants _gate).
    /// </summary>
    private void AddGatingBlock(double energy)
    {
        int generation = _generation;
        bool full = _pendingCount == _pending.Length;
        if (!full && !_integratedGate.TryEnter())
        {
            _pending[_pendingCount++] = (energy, generation);
            return;
        }

        if (full) _integratedGate.Enter();
        try
        {
            for (int i = 0; i < _pendingCount; i++)
            {
                if (_pending[i].Generation == _generation) _gatingBlocks.Add(_pending[i].Energy);
            }

            _pendingCount = 0;
            if (generation == _generation) _gatingBlocks.Add(energy);
        }
        finally
        {
            _integratedGate.Exit();
        }
    }

    private double MeanOfLast(int count)
    {
        int available = Math.Min(count, _subBlockCount);
        if (available == 0) return 0;

        double sum = 0;
        for (int i = 1; i <= available; i++) sum += _subBlocks[(_subBlockCount - i) % ShortTermSubBlocks];
        return sum / available;
    }

    private static double ToLufs(double meanSquare) =>
        meanSquare <= 0 ? double.NegativeInfinity : -0.691 + 10 * Math.Log10(meanSquare);

    /// <summary>
    /// The gating blocks above the absolute gate, sorted into 0.1 LU bins with their count and summed
    /// energy. Only the few bins next to the relative gate are looked at block by block, so the
    /// result is the same as gating every block, at a fixed cost.
    /// </summary>
    internal sealed class GatingHistogram
    {
        private const double BinsPerLu = 10;
        private const int BinCount = 1000; // -70 .. +30 LUFS; louder blocks share the last bin.

        private readonly int[] _counts = new int[BinCount];
        private readonly double[] _sums = new double[BinCount];
        private readonly List<double>?[] _blocks = new List<double>?[BinCount];
        private int _count;
        private double _sum;

        public void Add(double meanSquare)
        {
            double lufs = ToLufs(meanSquare);
            if (!(lufs > AbsoluteGate)) return;

            int bin = BinOf(lufs);
            _counts[bin]++;
            _sums[bin] += meanSquare;
            (_blocks[bin] ??= []).Add(meanSquare);
            _count++;
            _sum += meanSquare;
        }

        public void Clear()
        {
            Array.Clear(_counts);
            Array.Clear(_sums);
            foreach (var list in _blocks) list?.Clear();
            _count = 0;
            _sum = 0;
        }

        public double Integrated()
        {
            if (_count == 0) return double.NegativeInfinity;

            double threshold = ToLufs(_sum / _count) + RelativeGate;
            int thresholdBin = threshold > AbsoluteGate ? BinOf(threshold) : 0;
            int count = 0;
            double sum = 0;
            for (int bin = Math.Max(0, thresholdBin - 1); bin < BinCount; bin++)
            {
                if (_counts[bin] == 0) continue;
                if (bin > thresholdBin + 1 && bin < BinCount - 1)
                {
                    count += _counts[bin];
                    sum += _sums[bin];
                    continue;
                }

                // Next to the gate (or the open-ended top bin): decide block by block.
                foreach (double energy in _blocks[bin]!)
                {
                    if (ToLufs(energy) <= threshold) continue;
                    count++;
                    sum += energy;
                }
            }

            return count == 0 ? double.NegativeInfinity : ToLufs(sum / count);
        }

        private static int BinOf(double lufs) => (int)Math.Clamp((lufs - AbsoluteGate) * BinsPerLu, 0, BinCount - 1);
    }

    /// <summary>The two-stage K-weighting filter at 48 kHz (BS.1770-4, table 1 and 2).</summary>
    private sealed class KWeighting
    {
        private readonly Biquad _shelf = new(1.53512485958697, -2.69169618940638, 1.19839281085285, -1.69065929318241, 0.73248077421585);
        private readonly Biquad _highPass = new(1.0, -2.0, 1.0, -1.99004745483398, 0.99007225036621);

        public double Process(double x) => _highPass.Process(_shelf.Process(x));
    }

    private sealed class Biquad(double b0, double b1, double b2, double a1, double a2)
    {
        private double _z1;
        private double _z2;

        public double Process(double x)
        {
            double y = b0 * x + _z1;
            _z1 = b1 * x - a1 * y + _z2;
            _z2 = b2 * x - a2 * y;
            return y;
        }
    }
}
