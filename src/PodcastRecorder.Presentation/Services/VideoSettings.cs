using PodcastRecorder.Video;

namespace PodcastRecorder.App.Services;

/// <summary>"Kayıttan video": how scenes are planned and the picture's shape.</summary>
public sealed class VideoSettings
{
    /// <summary>"local" (on this computer), or a provider from <see cref="SpeechProviders"/> with a language model.</summary>
    public string Planner { get; set; } = VideoPlannerOption.Local;

    public string OpenAiModel { get; set; } = AiScenePlanner.DefaultModel;

    public string AzureOpenAiDeployment { get; set; } = AiScenePlanner.DefaultModel;

    /// <summary>"wide", "tall" or "square".</summary>
    public string Shape { get; set; } = "wide";

    public bool Captions { get; set; } = true;
}
