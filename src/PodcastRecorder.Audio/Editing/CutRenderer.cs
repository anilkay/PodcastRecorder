using NAudio.Wave;

namespace PodcastRecorder.Audio.Editing;

/// <summary>
/// Streams a source with the cuts left out. Every cut inside the recording is joined with a short
/// equal-power crossfade centred on the cut, made of audio that was going to be removed anyway,
/// so the result is exactly the source length minus the cuts and every file given the same cut
/// list (the mix and its tracks) comes out the same length. A cut at the very start fades in
/// what follows it; one at the end fades out what comes before it. A cut with a pause gets that
/// much room tone at its join, faded in from before the cut and out into what follows; the room
/// tone is the quietest stretch of the source heard so far, so its own hiss and hum go on.
/// </summary>
internal static class CutRenderer
{
    private const int BlockFrames = 8192;

    /// <param name="totalFrames">Length of the source in frames; cuts are clamped to it.</param>
    /// <param name="write">Receives interleaved samples in the source format.</param>
    /// <returns>The number of frames written.</returns>
    public static long Render(
        ISampleProvider source, IReadOnlyList<TimeRange> cuts, TimeSpan crossfade, long totalFrames,
        Action<float[], int, int> write, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
    {
        int rate = source.WaveFormat.SampleRate;
        int channels = source.WaveFormat.Channels;
        long fadeFrames = Math.Max(0, CutList.ToFrame(crossfade, rate));
        var spans = Plan(CutList.ToFrames(cuts, rate, totalFrames), fadeFrames, totalFrames);

        var input = new float[BlockFrames * channels];
        var output = new Output(write, BlockFrames * channels);
        var room = new RoomTone(rate, channels);
        int halfMax = (int)Math.Max(1, fadeFrames / 2);
        var tailA = new float[halfMax * 2 * channels];
        var headB = new float[halfMax * 2 * channels];
        int next = 0;
        long position = 0;
        int read;

        while ((read = source.Read(input, 0, input.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int frames = read / channels;
            for (int f = 0; f < frames; f++, position++)
            {
                while (next < spans.Count && position >= spans[next].WindowEnd)
                {
                    spans[next].Finish(tailA, headB, channels, output, room);
                    next++;
                }

                var frame = input.AsSpan(f * channels, channels);
                room.Add(frame);
                if (next >= spans.Count || position < spans[next].WindowStart)
                {
                    output.Add(frame, 1f);
                    continue;
                }

                spans[next].Take(position, frame, tailA, headB, channels, output);
            }

            if (totalFrames > 0) progress?.Report(Math.Min((double)position / totalFrames, 1));
        }

        // The source ran out early (its length was an estimate): keep what came before the cut.
        if (next < spans.Count) spans[next].Truncate(position, tailA, channels, output);

        output.Flush();
        return output.Written;
    }

    /// <summary>
    /// Merges cuts that leave less than one crossfade between them, then sizes each crossfade so
    /// it never reaches past half of the audio kept on either side.
    /// </summary>
    internal static List<CutSpan> Plan(IReadOnlyList<(long Start, long End, long Pause)> cuts, long fadeFrames, long totalFrames)
    {
        var merged = MergeCuts(cuts, fadeFrames);
        var spans = new List<CutSpan>(merged.Count);
        for (int i = 0; i < merged.Count; i++) spans.Add(SpanFor(merged, i, fadeFrames, totalFrames));
        return spans;
    }

    private static List<(long Start, long End, long Pause)> MergeCuts(IReadOnlyList<(long Start, long End, long Pause)> cuts, long fadeFrames)
    {
        var merged = new List<(long Start, long End, long Pause)>();
        foreach (var cut in cuts)
        {
            if (merged.Count > 0 && cut.Start - merged[^1].End < Math.Max(fadeFrames, 1))
            {
                var last = merged[^1];
                long end = Math.Max(last.End, cut.End);
                long pause = cut.End <= last.End ? last.Pause : Math.Min(last.Pause, cut.Pause);
                merged[^1] = (last.Start, end, pause);
            }
            else
            {
                merged.Add(cut);
            }
        }

        return merged;
    }

    private static CutSpan SpanFor(IReadOnlyList<(long Start, long End, long Pause)> merged, int i, long fadeFrames, long totalFrames)
    {
        var (a, b, pause) = merged[i];
        long keptBefore = a - (i > 0 ? merged[i - 1].End : 0);
        long keptAfter = (i + 1 < merged.Count ? merged[i + 1].Start : totalFrames) - b;
        if (a == 0) return new CutSpan(SpanKind.AtStart, a, b, Math.Min(fadeFrames, keptAfter / 2));
        if (b >= totalFrames) return new CutSpan(SpanKind.AtEnd, a, b, Math.Min(fadeFrames, keptBefore / 2));
        long half = Math.Min(fadeFrames / 2, Math.Min(keptBefore, keptAfter) / 2);
        return new CutSpan(SpanKind.Inside, a, b, half, pause);
    }

    internal enum SpanKind
    {
        AtStart,
        Inside,
        AtEnd,
    }

    /// <summary>
    /// One cut from frame <see cref="A"/> to <see cref="B"/>. Inside the recording the crossfade
    /// mixes [A-h, A+h) fading out with [B-h, B+h) fading in, h being <see cref="Fade"/>.
    /// </summary>
    internal sealed class CutSpan(SpanKind kind, long a, long b, long fade, long pause = 0)
    {
        /// <summary>Frames of room tone added at the join; only inside the recording.</summary>
        public long Pause => pause;

        public SpanKind Kind => kind;

        public long A => a;

        public long B => b;

        public long Fade => fade;

        public long WindowStart => kind switch
        {
            SpanKind.AtStart => 0,
            SpanKind.Inside => a - fade,
            _ => a - fade,
        };

        public long WindowEnd => kind switch
        {
            SpanKind.AtStart => b + fade,
            SpanKind.Inside => b + fade,
            _ => long.MaxValue,
        };

        public void Take(long position, Span<float> frame, float[] tailA, float[] headB, int channels, Output output)
        {
            switch (kind)
            {
                case SpanKind.AtStart:
                    if (position >= b) output.Add(frame, Ramp(position - b, fade, rising: true));
                    break;
                case SpanKind.AtEnd:
                    if (position < a) output.Add(frame, Ramp(position - (a - fade), fade, rising: false));
                    break;
                default:
                    if (position >= a - fade && position < a + fade) frame.CopyTo(tailA.AsSpan((int)(position - (a - fade)) * channels));
                    if (position >= b - fade && position < b + fade) frame.CopyTo(headB.AsSpan((int)(position - (b - fade)) * channels));
                    break;
            }
        }

        /// <summary>Called once the source has passed <see cref="WindowEnd"/>: writes the crossfade.</summary>
        public void Finish(float[] tailA, float[] headB, int channels, Output output, RoomTone room)
        {
            if (kind != SpanKind.Inside) return;

            long length = fade * 2;
            Span<float> mixed = stackalloc float[channels];
            if (pause > 0)
            {
                // Fade strictly before [a, b) into room tone, hold room tone for `pause`, then fade into [b, ...).
                var tone = room.Take(pause + length);
                for (long k = 0; k < pause + length; k++)
                {
                    for (int c = 0; c < channels; c++)
                    {
                        float sample = tone[k * channels + c];
                        if (k < fade)
                        {
                            sample = sample * Ramp(k, fade, rising: true) + tailA[k * channels + c] * Ramp(k, fade, rising: false);
                        }
                        else if (k >= pause + fade)
                        {
                            long j = k - (pause + fade);
                            sample = sample * Ramp(j, fade, rising: false) + headB[(fade + j) * channels + c] * Ramp(j, fade, rising: true);
                        }

                        mixed[c] = sample;
                    }

                    output.Add(mixed, 1f);
                }

                return;
            }

            float fadeOutGain, fadeInGain;
            for (long k = 0; k < length; k++)
            {
                fadeOutGain = Ramp(k, length, rising: false);
                fadeInGain = Ramp(k, length, rising: true);
                for (int c = 0; c < channels; c++)
                {
                    mixed[c] = tailA[k * channels + c] * fadeOutGain + headB[k * channels + c] * fadeInGain;
                }

                output.Add(mixed, 1f);
            }
        }

        /// <summary>The source ended at <paramref name="end"/> inside this cut's window.</summary>
        public void Truncate(long end, float[] tailA, int channels, Output output)
        {
            if (kind != SpanKind.Inside) return;

            long kept = Math.Min(end, a) - (a - fade);
            for (long k = 0; k < kept; k++)
            {
                output.Add(tailA.AsSpan((int)k * channels, channels), Ramp(k, fade, rising: false));
            }
        }

        /// <summary>S-curve equal-power gain at step <paramref name="k"/> of a fade <paramref name="length"/> frames long.</summary>
        internal static float Ramp(long k, long length, bool rising)
        {
            if (length <= 0) return 1f;
            double u = 0.5 - 0.5 * Math.Cos(Math.PI * (k + 0.5) / length);
            double angle = u * (Math.PI / 2);
            return (float)(rising ? Math.Sin(angle) : Math.Cos(angle));
        }
    }

    /// <summary>
    /// The quietest stretch of the source so far, kept to fill the pauses put in at joins. Until a
    /// quiet enough stretch has gone by, the pause is silent.
    /// </summary>
    internal sealed class RoomTone
    {
        /// <summary>Louder than this, in dBFS RMS, is not room tone but speech or music.</summary>
        private const double LoudestDb = -32;

        /// <summary>Quieter than this, in dBFS RMS, is digital silence (e.g. a muted mic), not room tone.</summary>
        private const double QuietestDb = -92;

        private readonly int _channels;
        private readonly int _blockFrames;
        private readonly int _blocks;
        private readonly int _shortBlocks;
        private readonly float[] _ring;
        private readonly double[] _blockEnergy;
        private float[]? _best;
        private double _bestEnergy = double.MaxValue;
        private float[]? _shortBest;
        private double _shortBestEnergy = double.MaxValue;
        private double _blockSum;
        private int _inBlock;
        private int _block;
        private int _filled;
        private double _windowEnergy;

        public RoomTone(int rate, int channels, double windowSeconds = 0.3, double blockSeconds = 0.01)
        {
            _channels = channels;
            _blockFrames = Math.Max(1, (int)(rate * blockSeconds));
            _blocks = Math.Max(1, (int)Math.Round(windowSeconds / blockSeconds));
            _shortBlocks = Math.Clamp((int)Math.Round(0.08 / blockSeconds), 1, _blocks);
            _ring = new float[_blockFrames * _blocks * channels];
            _blockEnergy = new double[_blocks];
        }

        public void Add(ReadOnlySpan<float> frame)
        {
            int at = (_block * _blockFrames + _inBlock) * _channels;
            for (int c = 0; c < _channels; c++)
            {
                _ring[at + c] = frame[c];
                _blockSum += frame[c] * frame[c];
            }

            if (++_inBlock < _blockFrames) return;
            CompleteBlock();
        }

        private void CompleteBlock()
        {
            _windowEnergy += _blockSum - _blockEnergy[_block];
            _blockEnergy[_block] = _blockSum;
            _blockSum = 0;
            _inBlock = 0;
            _block = (_block + 1) % _blocks;
            if (_block == 0)
            {
                _windowEnergy = 0;
                for (int i = 0; i < _blocks; i++) _windowEnergy += _blockEnergy[i];
            }
            else if (_windowEnergy < 0)
            {
                _windowEnergy = 0;
            }

            if (_filled < _blocks) _filled++;

            double minMeanSquare = Math.Pow(10, QuietestDb / 10);
            double maxMeanSquare = Math.Pow(10, LoudestDb / 10);
            double minBlockEnergy = minMeanSquare * _blockFrames * _channels;
            UpdateShortBest(minBlockEnergy, maxMeanSquare);
            UpdateBest(minBlockEnergy, minMeanSquare, maxMeanSquare);
        }

        private void UpdateShortBest(double minBlockEnergy, double maxMeanSquare)
        {
            if (_filled < _shortBlocks) return;
            double shortEnergy = 0;
            bool hasDigitalSilence = false;
            for (int i = 1; i <= _shortBlocks; i++)
            {
                double blockEnergy = _blockEnergy[(_block - i + _blocks) % _blocks];
                if (blockEnergy < minBlockEnergy)
                {
                    hasDigitalSilence = true;
                    break;
                }

                shortEnergy += blockEnergy;
            }

            double shortMeanSquare = shortEnergy / (_shortBlocks * _blockFrames * _channels);
            if (hasDigitalSilence || shortEnergy >= _shortBestEnergy || shortMeanSquare > maxMeanSquare) return;
            _shortBestEnergy = shortEnergy;
            int shortLen = _shortBlocks * _blockFrames * _channels;
            _shortBest ??= new float[shortLen];
            int first = (_block - _shortBlocks + _blocks) % _blocks * _blockFrames * _channels;
            int tail = Math.Min(shortLen, _ring.Length - first);
            Array.Copy(_ring, first, _shortBest, 0, tail);
            if (tail < shortLen) Array.Copy(_ring, 0, _shortBest, tail, shortLen - tail);
        }

        private void UpdateBest(double minBlockEnergy, double minMeanSquare, double maxMeanSquare)
        {
            if (_filled < _blocks || _windowEnergy >= _bestEnergy) return;
            double meanSquare = _windowEnergy / _ring.Length;
            if (meanSquare < minMeanSquare || meanSquare > maxMeanSquare) return;
            if (!AllBlocksAudible(minBlockEnergy)) return;

            _bestEnergy = _windowEnergy;
            _best ??= new float[_ring.Length];
            // Oldest block first.
            int split = _block * _blockFrames * _channels;
            Array.Copy(_ring, split, _best, 0, _ring.Length - split);
            Array.Copy(_ring, 0, _best, _ring.Length - split, split);
        }

        private bool AllBlocksAudible(double minBlockEnergy)
        {
            for (int i = 0; i < _blocks; i++)
            {
                if (_blockEnergy[i] < minBlockEnergy) return false;
            }

            return true;
        }

        /// <summary><paramref name="frames"/> of room tone; looped, with a short crossfade at each turn, if more is wanted than was kept.</summary>
        public float[] Take(long frames)
        {
            var tone = new float[frames * _channels];
            var source = _best ?? _shortBest;
            if (source is null) return tone;

            long kept = source.Length / _channels;
            long fade = Math.Min(kept / 4, _blockFrames);
            long step = Math.Max(1, kept - fade);
            for (long start = 0; start < frames; start += step)
            {
                for (long k = 0; k < kept && start + k < frames; k++)
                {
                    double gain = 1;
                    if (start > 0 && k < fade) gain = CutSpan.Ramp(k, fade, rising: true);
                    else if (k >= step && start + step < frames) gain = CutSpan.Ramp(k - step, fade, rising: false);
                    for (int c = 0; c < _channels; c++) tone[(start + k) * _channels + c] += (float)(source[k * _channels + c] * gain);
                }
            }

            return tone;
        }
    }

    /// <summary>Collects frames and hands them on in blocks.</summary>
    internal sealed class Output(Action<float[], int, int> write, int capacity)
    {
        private readonly float[] _buffer = new float[capacity];
        private int _count;

        public long Written { get; private set; }

        public void Add(ReadOnlySpan<float> frame, float gain)
        {
            if (_count + frame.Length > _buffer.Length) Flush();
            for (int c = 0; c < frame.Length; c++) _buffer[_count + c] = frame[c] * gain;
            _count += frame.Length;
            Written++;
        }

        public void Flush()
        {
            if (_count == 0) return;
            write(_buffer, 0, _count);
            _count = 0;
        }
    }
}
