using PodcastRecorder.App.Localization;

namespace PodcastRecorder.App.Services;

/// <summary>Who decides what the video shows; <see cref="Name"/> is in the current language.</summary>
public sealed record VideoPlannerOption(string Id, string NameKey)
{
    public const string Local = "local";

    public string Name => Loc.T(NameKey);

    public static IReadOnlyList<VideoPlannerOption> All { get; } =
    [
        new(Local, "Video_PlannerLocal"),
        new(SpeechProviders.OpenAi, "Provider_OpenAi"),
        new(SpeechProviders.AzureOpenAi, "Provider_AzureOpenAi"),
    ];
}

/// <summary>A picture size the platforms expect.</summary>
public sealed record VideoShapeOption(string Id, string NameKey, int Width, int Height)
{
    public string Name => Loc.T(NameKey);

    public static IReadOnlyList<VideoShapeOption> All { get; } =
    [
        new("wide", "Video_ShapeWide", 1920, 1080),
        new("tall", "Video_ShapeTall", 1080, 1920),
        new("square", "Video_ShapeSquare", 1080, 1080),
    ];
}
