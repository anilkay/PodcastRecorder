namespace PodcastRecorder.App.Services;

/// <summary>
/// File information that stays the same from episode to episode, plus the next episode number.
/// Title, year and description are per recording and not kept.
/// </summary>
public sealed class RecordingTagsSettings
{
    public string Artist { get; set; } = "";

    public string Album { get; set; } = "";

    public string Genre { get; set; } = "Podcast";

    public string? CoverImagePath { get; set; }

    public uint NextEpisode { get; set; } = 1;
}
