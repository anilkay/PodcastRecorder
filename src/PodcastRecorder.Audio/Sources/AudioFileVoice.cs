using NAudio.Wave;

namespace PodcastRecorder.Audio.Sources;

/// <summary>
/// A single playing file, converted to the mix format. Reports <see cref="IsFinished"/> once
/// the file has been read to the end.
/// </summary>
/// <remarks>
/// Decoding and disk reads run ahead on a background task into a buffer of about a second, so the
/// audio thread normally only copies samples and a slow disk or a costly decoder cannot make the
/// output stutter. If the buffer runs dry the audio thread decodes the rest itself, so what is
/// read is always exactly the file, in order, whatever the timing.
/// </remarks>
public sealed class AudioFileVoice : ISampleProvider, IDisposable
{
    private const int ChunkSamples = AudioFormat.SampleRate / 10 * AudioFormat.Channels;
    private const int CapacitySamples = AudioFormat.SampleRate * AudioFormat.Channels;

    private readonly WaveStream _reader;
    private readonly ISampleProvider _output;
    private readonly TimeSpan _startTime;

    // Held while decoding; whoever holds it is the only one reading the file.
    private readonly Lock _decodeGate = new();

    // Held briefly to move samples in or out of the ring.
    private readonly Lock _bufferGate = new();
    private readonly float[] _ring = new float[CapacitySamples];
    private readonly float[] _chunk = new float[ChunkSamples];
    private readonly SemaphoreSlim _wake = new(0);
    private int _ringStart;
    private int _ringCount;
    private bool _sourceEnded;
    private long _samplesRead;
    private volatile bool _disposed;

    public AudioFileVoice(string path, WaveStream reader)
    {
        Path = path;
        _reader = reader;
        _startTime = reader.CurrentTime;
        _output = FormatConversion.ToMixFormat(reader.ToSampleProvider());
        _ = Task.Run(PrefetchAsync);
    }

    public string Path { get; }

    public WaveFormat WaveFormat => _output.WaveFormat;

    /// <summary>How far playback has got: what has been read from the voice, not what was decoded ahead.</summary>
    public TimeSpan Position =>
        _startTime + AudioFormat.FramesToTime(Interlocked.Read(ref _samplesRead) / AudioFormat.Channels);

    public TimeSpan Duration => _reader.TotalTime;

    public bool IsFinished { get; private set; }

    public int Read(float[] buffer, int offset, int count)
    {
        if (IsFinished || _disposed)
        {
            return 0;
        }

        int total = TakeBuffered(buffer.AsSpan(offset, count), out bool ended);
        if (total < count && !ended)
        {
            // The read-ahead fell behind (or has not started yet): decode the rest here.
            lock (_decodeGate)
            {
                total += TakeBuffered(buffer.AsSpan(offset + total, count - total), out ended);
                if (!_disposed)
                {
                    while (total < count && !ended)
                    {
                        int read = _output.Read(buffer, offset + total, count - total);
                        if (read == 0)
                        {
                            lock (_bufferGate) _sourceEnded = true;
                            ended = true;
                            break;
                        }

                        total += read;
                    }
                }
            }
        }

        if (total < count && ended)
        {
            IsFinished = true;
        }

        Interlocked.Add(ref _samplesRead, total);
        if (!ended && _wake.CurrentCount == 0) _wake.Release();
        return total;
    }

    /// <summary>Copies what the read-ahead has ready; <paramref name="ended"/> says whether the file is fully decoded.</summary>
    private int TakeBuffered(Span<float> destination, out bool ended)
    {
        lock (_bufferGate)
        {
            int take = Math.Min(destination.Length, _ringCount);
            int first = Math.Min(take, _ring.Length - _ringStart);
            _ring.AsSpan(_ringStart, first).CopyTo(destination);
            _ring.AsSpan(0, take - first).CopyTo(destination[first..]);
            _ringStart = (_ringStart + take) % _ring.Length;
            _ringCount -= take;
            ended = _sourceEnded && _ringCount == 0;
            return take;
        }
    }

    private async Task PrefetchAsync()
    {
        try
        {
            while (!_disposed)
            {
                FillAhead();
                if (_sourceEnded || _disposed) return;
                await _wake.WaitAsync().ConfigureAwait(false);
            }
        }
        catch (Exception)
        {
            // A decoding error here is met again (and reported) by the audio thread's own read.
        }
    }

    private void FillAhead()
    {
        while (true)
        {
            lock (_bufferGate)
            {
                if (_sourceEnded || CapacitySamples - _ringCount < ChunkSamples) return;
            }

            lock (_decodeGate)
            {
                if (_disposed) return;
                int read = _output.Read(_chunk, 0, ChunkSamples);
                lock (_bufferGate)
                {
                    if (read == 0)
                    {
                        _sourceEnded = true;
                        return;
                    }

                    int end = (_ringStart + _ringCount) % _ring.Length;
                    int first = Math.Min(read, _ring.Length - end);
                    _chunk.AsSpan(0, first).CopyTo(_ring.AsSpan(end));
                    _chunk.AsSpan(first, read - first).CopyTo(_ring);
                    _ringCount += read;
                }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _wake.Release();

        // Waits for a chunk being decoded ahead, so the file is not closed under it.
        lock (_decodeGate) _reader.Dispose();
    }
}
