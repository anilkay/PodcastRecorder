using Avalonia.Input;
using Avalonia.Platform.Storage;
using PodcastRecorder.Audio.Sources;

namespace PodcastRecorder.App.Views;

internal static class DragFormats
{
    /// <summary>Files dragged from the folder browser, inside the app.</summary>
    public static readonly DataFormat<string> BrowserFile = DataFormat.CreateInProcessFormat<string>("PodcastRecorder.BrowserFile");

    public static IEnumerable<string> DroppedAudioFiles(DragEventArgs e)
    {
        var paths = e.DataTransfer.TryGetValues(BrowserFile) is { } own
            ? own
            : (e.DataTransfer.TryGetFiles() ?? []).Select(f => f.TryGetLocalPath()).OfType<string>();
        return paths.Where(AudioFiles.IsSupported);
    }
}
