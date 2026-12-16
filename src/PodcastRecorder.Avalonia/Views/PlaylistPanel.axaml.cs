using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using PodcastRecorder.App.ViewModels;

namespace PodcastRecorder.App.Views;

public partial class PlaylistPanel : UserControl
{
    public PlaylistPanel()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, FileDrop_DragOver);
        AddHandler(DragDrop.DropEvent, FileDrop_Drop);
    }

    private void PlaylistList_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (DataContext is PlaylistViewModel { PlayCommand: { } play } && play.CanExecute(null)) play.Execute(null);
    }

    private void FileDrop_DragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = DropTarget(e) is not null && DragFormats.DroppedAudioFiles(e).Any() ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void FileDrop_Drop(object? sender, DragEventArgs e)
    {
        if (DropTarget(e) is PlaylistViewModel playlist)
        {
            playlist.AddFiles(DragFormats.DroppedAudioFiles(e).ToList());
        }

        e.Handled = true;
    }

    private object? DropTarget(DragEventArgs e)
    {
        for (var visual = e.Source as Visual; visual is not null; visual = visual.GetVisualParent())
        {
            if (ReferenceEquals(visual, PlaylistList)) return DataContext;
        }

        return null;
    }
}
