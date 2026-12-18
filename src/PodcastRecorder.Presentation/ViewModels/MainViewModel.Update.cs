using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PodcastRecorder.App.Localization;
using PodcastRecorder.App.Services;

namespace PodcastRecorder.App.ViewModels;

// "Yeni sürüm çıktı": a bar under the record bar when GitHub has a newer release.
public partial class MainViewModel
{
    /// <summary>The newer release, while its bar is shown.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUpdateVisible), nameof(UpdateText))]
    public partial UpdateInfo? Update { get; set; }

    public bool IsUpdateVisible => Update is not null;

    public string UpdateText => Update is { } u ? Loc.F("Update_Available", u.Version, UpdateChecker.Current) : "";

    /// <summary>Checks a few seconds after start-up, so it never slows the window down; skipped when turned off in settings.</summary>
    private async Task CheckForUpdateAsync()
    {
        if (!_settings.CheckForUpdates) return;
        await Task.Delay(TimeSpan.FromSeconds(3), CancellationToken.None);
        var update = await UpdateChecker.CheckAsync(CancellationToken.None);
        // "Kapat" on a version hides it for good; the next version shows the bar again.
        if (update is null || _disposed || update.Version.ToString() == _settings.DismissedUpdate) return;
        _ui.Post(_ => Update = update, null);
    }

    [RelayCommand]
    private void DownloadUpdate()
    {
        if (Update is { } u) _shell.OpenUrl(u.DownloadUrl);
    }

    [RelayCommand]
    private void OpenUpdatePage()
    {
        if (Update is { } u) _shell.OpenUrl(u.PageUrl);
    }

    [RelayCommand]
    private void DismissUpdate()
    {
        if (Update is { } u) _settings.DismissedUpdate = u.Version.ToString();
        Update = null;
    }
}
