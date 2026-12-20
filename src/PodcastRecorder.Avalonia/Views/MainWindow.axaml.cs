using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PodcastRecorder.App.Localization;
using PodcastRecorder.App.ViewModels;
using PodcastRecorder.Audio.Sources;

namespace PodcastRecorder.App.Views;

/// <summary>
/// Code-behind handles what bindings cannot: the jingle pad keys and the small help and file
/// info windows.
/// </summary>
public partial class MainWindow : Window
{
    /// <summary>Keys held down, so auto-repeat does not toggle a jingle again and again.</summary>
    private readonly HashSet<Key> _heldKeys = [];

    /// <summary>The logo in the help header (the window icon is the same picture).</summary>
    private static readonly Lazy<Bitmap> LogoBitmap =
        new(() => new Bitmap(AssetLoader.Open(new Uri("avares://PodcastRecorder.Avalonia/Assets/logo.png"))));

    public MainWindow()
    {
        InitializeComponent();

        if (Screens.Primary is { } screen)
        {
            var desktop = screen.WorkingArea.Size.ToSize(screen.Scaling);
            MinHeight = Math.Min(MinHeight, desktop.Height);
            Height = Math.Min(Height, desktop.Height);
            Width = Math.Min(Width, desktop.Width);
        }

        AddHandler(KeyDownEvent, JingleKey_KeyDown, RoutingStrategies.Bubble);
        AddHandler(KeyUpEvent, (_, e) => _heldKeys.Remove(e.Key), RoutingStrategies.Tunnel);
        // A key released in another window never reaches this one; without this the next press
        // would look like auto-repeat and be ignored.
        Deactivated += (_, _) => _heldKeys.Clear();
    }

    private MainViewModel? ViewModel => DataContext as MainViewModel;

    /// <summary>
    /// Plays the pad whose key was pressed. Handled here because a key binding needs a modifier
    /// for plain letter and digit keys to be useful next to text boxes.
    /// </summary>
    private void JingleKey_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.F1)
        {
            ShowHelp();
            e.Handled = true;
            return;
        }

        bool repeat = !_heldKeys.Add(e.Key);
        if (e.Handled || repeat || e.KeyModifiers != KeyModifiers.None
            || e.Source is TextBox || FocusManager?.GetFocusedElement() is TextBox
            || ViewModel is not { } vm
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

    private void RecordingTags_Click(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } vm) _ = new RecordingTagsWindow { DataContext = vm.Tags }.ShowDialog(this);
    }

    private void Help_Click(object? sender, RoutedEventArgs e) => ShowHelp();

    /// <summary>Shows the shortcut list in a monospace font so the key column lines up.</summary>
    private void ShowHelp()
    {
        if (ViewModel is null) return;
        var ok = new Button
        {
            Content = Loc.T("Help_Ok"),
            IsDefault = true,
            IsCancel = true,
            MinWidth = 90,
            Margin = new Thickness(0, 16, 0, 0),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
        };
        // Header: the logo with the app name and version (the main window's title).
        var header = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Margin = new Thickness(0, 0, 0, 14),
            Children =
            {
                new Image { Source = LogoBitmap.Value, Width = 40, Height = 40, Margin = new Thickness(0, 0, 12, 0) },
                new TextBlock
                {
                    Text = Title,
                    FontSize = 18,
                    FontWeight = Avalonia.Media.FontWeight.SemiBold,
                    VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                },
            },
        };
        var monoFont = this.FindResource("MonoFont") as Avalonia.Media.FontFamily
            ?? new Avalonia.Media.FontFamily("Cascadia Mono, Consolas, Menlo, DejaVu Sans Mono, monospace");
        var help = new Window
        {
            Title = MainViewModel.HelpTitle,
            Icon = Icon,
            SizeToContent = SizeToContent.WidthAndHeight,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ShowInTaskbar = false,
            Content = new StackPanel
            {
                Margin = new Thickness(20, 16, 20, 16),
                Children =
                {
                    header,
                    new TextBlock { Text = MainViewModel.HelpShortcuts, FontFamily = monoFont, FontSize = 13 },
                    ok,
                },
            },
        };
        ok.Click += (_, _) => help.Close();
        _ = help.ShowDialog(this);
    }
}
