using System.Windows;

namespace PodcastRecorder.App.Services;

public sealed class LiveSettingsDialog : ILiveSettingsDialog
{
    public bool Edit(LiveStreamSettings settings)
    {
        bool? shown = new LiveSettingsWindow(settings) { Owner = Application.Current.MainWindow }.ShowDialog();
        return shown.GetValueOrDefault();
    }
}
