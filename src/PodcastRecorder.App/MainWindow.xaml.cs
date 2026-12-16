using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using PodcastRecorder.App.ViewModels;
using PodcastRecorder.Audio.Sources;
using PodcastRecorder.App.Localization;

namespace PodcastRecorder.App;

/// <summary>
/// Code-behind only handles drag and drop, which WPF does not expose to bindings, and the
/// jingle pad keys, which depend on the pads in the view model.
/// </summary>
public partial class MainWindow : Window
{
    private Point _dragStart;
    private BrowserEntry? _dragEntry;

    public MainWindow()
    {
        InitializeComponent();
        KeyDown += JingleKey_KeyDown;
    }

    /// <summary>
    /// Plays the pad whose key was pressed. Handled here because <see cref="KeyBinding"/> does not
    /// accept plain letter and digit keys without a modifier.
    /// </summary>
    private void JingleKey_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Handled || e.IsRepeat || Keyboard.Modifiers != ModifierKeys.None
            || e.OriginalSource is TextBoxBase or PasswordBox
            || Keyboard.FocusedElement is TextBoxBase or PasswordBox
            || DataContext is not MainViewModel vm
            || vm.SelectedTab != 0)
        {
            return;
        }

        char? key = e.Key switch
        {
            >= Key.D0 and <= Key.D9 => (char)('0' + (e.Key - Key.D0)),
            >= Key.A and <= Key.Z => (char)('A' + (e.Key - Key.A)),
            _ => null,
        };
        if (key is { } k && vm.Jingles.CellForShortcut(k) is { } cell)
        {
            cell.ToggleCommand.Execute(null);
            e.Handled = true;
        }
    }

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

    private void AiClose_Click(object sender, RoutedEventArgs e) => AiExpander.IsExpanded = false;

    private void ScrollToServiceSettings() =>
        Dispatcher.BeginInvoke(() =>
        {
            if (ServiceSettings.IsExpanded) ServiceSettings.BringIntoView();
        }, DispatcherPriority.Loaded);

    private void RecordingTags_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            new RecordingTagsWindow { Owner = this, DataContext = vm.Tags }.ShowDialog();
        }
    }

    /// <summary>Shows the shortcut list in a monospace font so the key column lines up (MessageBox cannot).</summary>
    private void Help_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm) return;
        var text = new TextBlock { Text = vm.HelpShortcuts, FontFamily = new FontFamily("Consolas"), FontSize = 13 };
        var ok = new Button { Content = Loc.T("Help_Ok"), IsDefault = true, IsCancel = true, MinWidth = 90, Style = (Style)FindResource("PrimaryButton"),
            Margin = new Thickness(0, 16, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        // Header: the logo with the app name and version (the main window's title).
        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 14),
            Children =
            {
                new Image { Source = (ImageSource)FindResource("LogoImage"), Width = 40, Height = 40, Margin = new Thickness(0, 0, 12, 0) },
                new TextBlock { Text = Title, FontSize = 18, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        var help = new Window
        {
            Title = vm.HelpTitle,
            Owner = this,
            Icon = Icon,
            SizeToContent = SizeToContent.WidthAndHeight,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Content = new StackPanel { Margin = new Thickness(20, 16, 20, 16), Children = { header, text, ok } },
        };
        help.SetResourceReference(BackgroundProperty, "WindowBrush");
        help.SetResourceReference(ForegroundProperty, "TextBrush");
        help.ShowDialog();
    }

    private void BrowserList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(null);
        _dragEntry = ItemsControl.ContainerFromElement(BrowserList, (DependencyObject)e.OriginalSource) is ListBoxItem item
            ? item.DataContext as BrowserEntry
            : null;
    }

    private void BrowserList_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _dragEntry is not { IsFolder: false } entry)
        {
            return;
        }

        var delta = e.GetPosition(null) - _dragStart;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _dragEntry = null;
        DragDrop.DoDragDrop(BrowserList, new DataObject(DataFormats.FileDrop, new[] { entry.FullPath }), DragDropEffects.Copy);
    }

    private void FileDrop_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = DroppedAudioFiles(e).Any() ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Playlist_Drop(object sender, DragEventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            vm.Playlist.AddFiles(DroppedAudioFiles(e));
        }
    }

    private void JingleCell_Drop(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: JingleCellViewModel cell }
            && DroppedAudioFiles(e).FirstOrDefault() is { } path)
        {
            cell.Assign(path);
        }

        e.Handled = true;
    }

    private static IEnumerable<string> DroppedAudioFiles(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) is string[] files ? files.Where(AudioFiles.IsSupported) : [];
}
