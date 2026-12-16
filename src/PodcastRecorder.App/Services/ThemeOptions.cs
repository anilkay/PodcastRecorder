using PodcastRecorder.App.Localization;

namespace PodcastRecorder.App.Services;

public enum AppTheme
{
    /// <summary>Follows the system's light or dark setting.</summary>
    System,
    Light,
    Dark,
}

/// <summary>A theme choice; <see cref="Name"/> is in the current language.</summary>
public sealed record ThemeOption(AppTheme Theme, string NameKey)
{
    public string Name => Loc.T(NameKey);
}

public static class ThemeOptions
{
    public static IReadOnlyList<ThemeOption> All { get; } =
    [
        new(AppTheme.System, "Theme_System"),
        new(AppTheme.Light, "Theme_Light"),
        new(AppTheme.Dark, "Theme_Dark"),
    ];
}

public interface IThemeService
{
    void Apply(AppTheme theme);
}
