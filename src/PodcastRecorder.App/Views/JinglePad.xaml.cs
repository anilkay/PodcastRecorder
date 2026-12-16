using System.Windows;
using System.Windows.Controls;
using PodcastRecorder.App.ViewModels;

namespace PodcastRecorder.App.Views;

public partial class JinglePad : UserControl
{
    public JinglePad() => InitializeComponent();

    private void FileDrop_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = DragFormats.DroppedAudioFiles(e).Any() ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void JingleCell_Drop(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: JingleCellViewModel cell }
            && DragFormats.DroppedAudioFiles(e).FirstOrDefault() is { } path)
        {
            cell.Assign(path);
        }

        e.Handled = true;
    }
}
