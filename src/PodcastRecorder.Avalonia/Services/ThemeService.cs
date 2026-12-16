using Avalonia;
using Avalonia.Styling;

namespace PodcastRecorder.App.Services;

/// <summary>
/// Switches between light and dark: Avalonia's Fluent theme variant, which also picks the app's
/// colours from the theme dictionaries in App.axaml. Same API as the WPF app's ThemeService.
/// </summary>
public sealed class ThemeService : IThemeService
{
    public void Apply(AppTheme theme)
    {
        if (Application.Current is not { } app) return;
        app.RequestedThemeVariant = theme switch
        {
            AppTheme.Light => ThemeVariant.Light,
            AppTheme.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
    }
}
