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
/// Code-behind handles the jingle pad keys, which depend on the pads in the view model, and the
/// small help and file info windows.
/// </summary>
public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        var desktop = SystemParameters.WorkArea;
        MinHeight = Math.Min(MinHeight, desktop.Height);
        Height = Math.Min(Height, desktop.Height);
        Width = Math.Min(Width, desktop.Width);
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
        if (DataContext is not MainViewModel) return;
        var text = new TextBlock { Text = MainViewModel.HelpShortcuts, FontFamily = new FontFamily("Consolas"), FontSize = 13 };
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
            Title = MainViewModel.HelpTitle,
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
}
