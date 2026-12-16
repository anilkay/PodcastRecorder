using NAudio.Wave;
using PodcastRecorder.Audio.Denoising;
using PodcastRecorder.Audio.Masking;

namespace PodcastRecorder.Audio.Editing;

/// <summary>The processing every edited file goes through before its cuts: turned-down breaths, noise reduction, voice mask.</summary>
internal static class EditChain
{
    /// <summary>Wraps <paramref name="source"/>; dispose <paramref name="owned"/> (the denoiser, if any) after reading.</summary>
    public static ISampleProvider Apply(ISampleProvider source, IReadOnlyList<GainRange>? reductions, bool reduceNoise,
        VoiceMaskStyle? mask, out IDisposable? owned)
    {
        if (reductions is { Count: > 0 }) source = new ReducedFile(source, reductions);
        var denoised = reduceNoise ? new DenoisedFile(source) : null;
        owned = denoised;
        source = (ISampleProvider?)denoised ?? source;
        if (mask is { } style) source = new MaskedFile(source, style);
        return source;
    }
}
