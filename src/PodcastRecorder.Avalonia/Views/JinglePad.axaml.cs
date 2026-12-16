using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using PodcastRecorder.App.ViewModels;

namespace PodcastRecorder.App.Views;

public partial class JinglePad : UserControl
{
    public JinglePad()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, FileDrop_DragOver);
        AddHandler(DragDrop.DropEvent, FileDrop_Drop);
    }

    private static void FileDrop_DragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = CellTarget(e) is not null && DragFormats.DroppedAudioFiles(e).Any() ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private static void FileDrop_Drop(object? sender, DragEventArgs e)
    {
        if (CellTarget(e) is { } cell && DragFormats.DroppedAudioFiles(e).FirstOrDefault() is { } path)
        {
            cell.Assign(path);
        }

        e.Handled = true;
    }

    private static JingleCellViewModel? CellTarget(DragEventArgs e)
    {
        for (var visual = e.Source as Visual; visual is not null; visual = visual.GetVisualParent())
        {
            if (visual is Button { DataContext: JingleCellViewModel cell }) return cell;
        }

        return null;
    }
}
