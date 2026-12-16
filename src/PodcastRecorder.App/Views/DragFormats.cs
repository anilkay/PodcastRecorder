using System.Windows;
using PodcastRecorder.Audio.Sources;

namespace PodcastRecorder.App.Views;

internal static class DragFormats
{
    public static readonly string Files = DataFormats.FileDrop;

    public static IEnumerable<string> DroppedAudioFiles(DragEventArgs e) =>
        e.Data.GetData(Files) is string[] files ? files.Where(AudioFiles.IsSupported) : [];
}
