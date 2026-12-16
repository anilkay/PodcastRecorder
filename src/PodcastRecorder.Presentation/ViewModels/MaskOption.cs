using PodcastRecorder.App.Localization;
using PodcastRecorder.Audio.Masking;

namespace PodcastRecorder.App.ViewModels;

/// <summary>One entry of a voice mask picker: no mask, or a style. <see cref="Name"/> is in the current language.</summary>
public sealed record MaskOption(VoiceMaskStyle? Style, string NameKey)
{
    public static MaskOption None { get; } = new(null, "Mask_None");

    /// <summary>Yok, Kalın, İnce, Robot: the same list on the record bar, the microphone strips and the Düzenle tab.</summary>
    public static IReadOnlyList<MaskOption> All { get; } =
    [
        None,
        new(VoiceMaskStyle.Deep, "Mask_Deep"),
        new(VoiceMaskStyle.High, "Mask_High"),
        new(VoiceMaskStyle.Robot, "Mask_Robot"),
    ];

    public string Name => Loc.T(NameKey);

    public static MaskOption For(VoiceMaskStyle? style) => All.First(o => o.Style == style);
}
