using PodcastRecorder.App.Localization;
using PodcastRecorder.Audio;

namespace PodcastRecorder.App.ViewModels;

/// <summary>A ducking mode; <see cref="Name"/> is in the current language.</summary>
public sealed record DuckingModeOption(DuckingMode Mode, string NameKey)
{
    public string Name => Loc.T(NameKey);
}
