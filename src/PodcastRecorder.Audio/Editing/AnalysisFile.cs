using NAudio.Wave;
using PodcastRecorder.Audio.Denoising;
using PodcastRecorder.Audio.Sources;

namespace PodcastRecorder.Audio.Editing;

/// <summary>
/// A recording opened for one of the detectors to read through once: decoded, in the mix format
/// when RNNoise or the caller needs it, and cleaned with RNNoise when asked.
/// </summary>
internal sealed class AnalysisFile : IDisposable
{
    private readonly WaveStream _reader;
    private readonly DenoisedFile? _denoised;

    private AnalysisFile(WaveStream reader, bool reduceNoise, bool mixFormat)
    {
        _reader = reader;
        var source = reduceNoise || mixFormat ? FormatConversion.ToMixFormat(reader.ToSampleProvider()) : reader.ToSampleProvider();
        _denoised = reduceNoise ? new DenoisedFile(source) : null;
        Samples = (ISampleProvider?)_denoised ?? source;
    }

    /// <param name="mixFormat">Resample to the mix format even without noise reduction.</param>
    public static AnalysisFile Open(string path, bool reduceNoise, bool mixFormat = false)
    {
        var reader = AudioFiles.Open(path);
        try
        {
            return new AnalysisFile(reader, reduceNoise, mixFormat);
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    /// <summary>The samples to analyse: the cleaned ones when noise reduction is on.</summary>
    public ISampleProvider Samples { get; }

    /// <summary>The length of the recording as its decoder reports it.</summary>
    public TimeSpan Length => _reader.TotalTime;

    public void Dispose()
    {
        _denoised?.Dispose();
        _reader.Dispose();
    }
}
