using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using PodcastRecorder.App.Localization;

namespace PodcastRecorder.App.Views;

public partial class AiPanel : UserControl
{
    public AiPanel()
    {
        InitializeComponent();
        SystemVoicesTab.Header = Loc.T(OperatingSystem.IsWindows() ? "Main_WindowsSesleri" : "Cross_SystemVoices");
        string helpKey;
        if (OperatingSystem.IsWindows()) helpKey = "Main_InternetsizVeUcretsizdirTurkceSes";
        else if (OperatingSystem.IsMacOS()) helpKey = "Cross_SystemVoicesMac";
        else helpKey = "Cross_SystemVoicesLinux";
        SystemVoicesHelp.Text = Loc.T(helpKey);
        ServiceSettings.PropertyChanged += (_, e) =>
        {
            if (e.Property == Expander.IsExpandedProperty) ScrollToServiceSettings();
        };
        ServiceTabs.SelectionChanged += (_, e) =>
        {
            // SelectionChanged also bubbles up from the combo boxes inside the tabs.
            if (ReferenceEquals(e.Source, ServiceTabs)) ScrollToServiceSettings();
        };
    }

    private void ServiceSettingsButton_Click(object? sender, RoutedEventArgs e) => ScrollToServiceSettings();

    private void AiClose_Click(object? sender, RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is MainWindow window) window.CollapseAi();
    }

    /// <summary>
    /// Scrolls "Servis ayarları" into view when it opens or its tab changes (a ⚙ Ayarlar button or a
    /// missing key), since it sits at the bottom of the AI panel.
    /// </summary>
    private void ScrollToServiceSettings() =>
        Dispatcher.UIThread.Post(() =>
        {
            if (ServiceSettings.IsExpanded) ServiceSettings.BringIntoView();
        }, DispatcherPriority.Background);
}
