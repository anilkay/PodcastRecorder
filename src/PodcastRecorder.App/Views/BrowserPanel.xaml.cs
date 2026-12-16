using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PodcastRecorder.App.ViewModels;

namespace PodcastRecorder.App.Views;

public partial class BrowserPanel : UserControl
{
    private Point _dragStart;
    private BrowserEntry? _dragEntry;

    public BrowserPanel() => InitializeComponent();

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
        DragDrop.DoDragDrop(BrowserList, new DataObject(DragFormats.Files, new[] { entry.FullPath }), DragDropEffects.Copy);
    }
}
