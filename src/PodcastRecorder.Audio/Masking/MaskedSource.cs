using NAudio.Wave;

namespace PodcastRecorder.Audio.Masking;

/// <summary>
/// A live source (a microphone) with <see cref="VoiceMasker"/> in its path, switchable while on air.
/// Off, it passes the microphone through untouched; on, everything after it (mix, recording,
/// tracks, stream, headphones) hears only the masked voice.
/// </summary>
public sealed class MaskedSource : ISampleProvider
{
    private readonly ISampleProvider _source;
    private float[] _scratch = [];

    public MaskedSource(ISampleProvider source, VoiceMaskStyle style = VoiceMaskStyle.Deep, bool enabled = false)
    {
        _source = source;
        Masker = new VoiceMasker(source.WaveFormat.Channels, style, enabled);
    }

    public VoiceMasker Masker { get; }

    /// <summary>The unmasked source (the microphone, or its noise reduction).</summary>
    public ISampleProvider Source => _source;

    public WaveFormat WaveFormat => _source.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        if (_scratch.Length < count) _scratch = new float[count];
        int read = _source.Read(_scratch, 0, count);
        read -= read % WaveFormat.Channels;
        Masker.Process(_scratch.AsSpan(0, read), buffer.AsSpan(offset, read));
        return read;
    }
}

/// <summary>
/// A file-length source with its voice masked, sample-aligned with the original: the masker's
/// delay is dropped at the start and flushed out at the end, so a masked track keeps the exact
/// length and timing of its original (and its cuts still fall in the right places).
/// </summary>
public sealed class MaskedFile : ISampleProvider
{
    private readonly ISampleProvider _source;
    private readonly VoiceMasker _masker;
    private readonly int _channels;
    private float[] _scratch = [];
    private int _toSkip;
    private int _flushLeft;
    private bool _sourceEnded;

    public MaskedFile(ISampleProvider source, VoiceMaskStyle style)
    {
        _source = source;
        _channels = source.WaveFormat.Channels;
        _masker = new VoiceMasker(_channels, style, enabled: true);
        _toSkip = _flushLeft = VoiceMasker.LatencyFrames(style) * _channels;
    }

    public WaveFormat WaveFormat => _source.WaveFormat;

    public int Read(float[] buffer, int offset, int count)
    {
        count -= count % _channels;
        int total = 0;
        while (total < count)
        {
            int want = count - total;
            if (_scratch.Length < want) _scratch = new float[want];

            int got;
            if (!_sourceEnded)
            {
                got = _source.Read(_scratch, 0, want);
                got -= got % _channels;
                if (got == 0)
                {
                    _sourceEnded = true;
                    continue;
                }
            }
            else
            {
                // Push silence through to get the last of the real audio out.
                got = Math.Min(want, _flushLeft);
                if (got == 0) break;
                _scratch.AsSpan(0, got).Clear();
                _flushLeft -= got;
            }

            var processed = buffer.AsSpan(offset + total, got);
            _masker.Process(_scratch.AsSpan(0, got), processed);

            int skip = Math.Min(_toSkip, got);
            if (skip > 0)
            {
                processed[skip..].CopyTo(processed);
                _toSkip -= skip;
                got -= skip;
            }

            total += got;
        }

        return total;
    }
}
