using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PodcastRecorder.App.Views;

public partial class AiPanel : UserControl
{
    public AiPanel() => InitializeComponent();

    /// <summary>
    /// Scrolls "Servis ayarları" into view when it opens or its tab changes (a ⚙ Ayarlar button or a
    /// missing key), since it sits at the bottom of the AI panel.
    /// </summary>
    private void ServiceSettings_Changed(object sender, RoutedEventArgs e)
    {
        // SelectionChanged also bubbles up from the combo boxes inside the tabs.
        if (ReferenceEquals(e.OriginalSource, sender)) ScrollToServiceSettings();
    }

    /// <summary>A ⚙ Ayarlar button: scroll even when the settings were already open on that tab.</summary>
    private void ServiceSettingsButton_Click(object sender, RoutedEventArgs e) => ScrollToServiceSettings();

    private void AiClose_Click(object sender, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow window) window.CollapseAi();
    }

    private void ScrollToServiceSettings() =>
        Dispatcher.BeginInvoke(() =>
        {
            if (ServiceSettings.IsExpanded) ServiceSettings.BringIntoView();
        }, DispatcherPriority.Loaded);
}
