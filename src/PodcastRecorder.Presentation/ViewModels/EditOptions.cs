using PodcastRecorder.Audio.Editing;

namespace PodcastRecorder.App.ViewModels;

/// <summary>A loudness preset as the automatic edit offers it.</summary>
public sealed record LoudnessPresetOption(string Id, string DisplayName)
{
    public override string ToString() => DisplayName;
}

/// <summary>What to do with breaths, as the "Düzenle" tab offers it.</summary>
public sealed record BreathOption(BreathAction Action, string DisplayName)
{
    public override string ToString() => DisplayName;
}
