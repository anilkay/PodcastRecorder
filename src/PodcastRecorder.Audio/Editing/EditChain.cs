using NAudio.Wave;
using PodcastRecorder.Audio.Denoising;
using PodcastRecorder.Audio.Masking;

namespace PodcastRecorder.Audio.Editing;

/// <summary>The processing every edited file goes through before its cuts: turned-down breaths, microphone repair, noise reduction, voice mask.</summary>
internal static class EditChain
{
    /// <summary>Wraps <paramref name="source"/>; dispose <paramref name="owned"/> (the denoiser, if any) after reading.</summary>
    public static ISampleProvider Apply(ISampleProvider source, IReadOnlyList<GainRange>? reductions, bool reduceNoise,
        VoiceMaskStyle? mask, out IDisposable? owned, RepairPlan? repair = null)
    {
        if (reductions is { Count: > 0 }) source = new ReducedFile(source, reductions);
        // Hum and rumble come out before the noise reduction, the tone is corrected after it.
        if (repair?.PreStages() is { Count: > 0 } pre) source = new RepairFilter(source, pre);
        var denoised = reduceNoise ? new DenoisedFile(source) : null;
        owned = denoised;
        source = (ISampleProvider?)denoised ?? source;
        if (repair?.PostStages() is { Count: > 0 } post) source = new RepairFilter(source, post);
        if (mask is { } style) source = new MaskedFile(source, style);
        return source;
    }
}
