using System.Windows;
using System.Windows.Controls;
using PodcastRecorder.App.ViewModels;

namespace PodcastRecorder.App.Views;

public partial class PlaylistPanel : UserControl
{
    public PlaylistPanel() => InitializeComponent();

    private void FileDrop_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = DragFormats.DroppedAudioFiles(e).Any() ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void Playlist_Drop(object sender, DragEventArgs e)
    {
        if (DataContext is PlaylistViewModel playlist)
        {
            playlist.AddFiles(DragFormats.DroppedAudioFiles(e));
        }
    }
}
