using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using PodcastRecorder.App.ViewModels;

namespace PodcastRecorder.App.Views;

public partial class BrowserPanel : UserControl
{
    private PointerPressedEventArgs? _dragStart;
    private BrowserEntry? _dragEntry;

    public BrowserPanel()
    {
        InitializeComponent();
        // Tunnel: the list box marks the press as handled when it selects the item.
        BrowserList.AddHandler(PointerPressedEvent, BrowserList_PointerPressed, RoutingStrategies.Tunnel);
        BrowserList.AddHandler(PointerMovedEvent, BrowserList_PointerMoved, RoutingStrategies.Tunnel);
    }

    private void BrowserList_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is FolderBrowserViewModel { OpenCommand: { } open } && open.CanExecute(null)) open.Execute(null);
    }

    private void BrowserList_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _dragStart = e.GetCurrentPoint(BrowserList).Properties.IsLeftButtonPressed ? e : null;
        _dragEntry = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.DataContext as BrowserEntry;
    }

    private async void BrowserList_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (_dragStart is not { } start || _dragEntry is not { IsFolder: false } entry
            || !e.GetCurrentPoint(BrowserList).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var delta = e.GetPosition(BrowserList) - start.GetPosition(BrowserList);
        if (Math.Abs(delta.X) < 4 && Math.Abs(delta.Y) < 4) return;

        _dragStart = null;
        _dragEntry = null;
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(DragFormats.BrowserFile, entry.FullPath));
        await DragDrop.DoDragDropAsync(start, data, DragDropEffects.Copy);
    }
}
