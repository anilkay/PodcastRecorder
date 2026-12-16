namespace PodcastRecorder.App.Services;

/// <summary>Opens things outside the app: folders, files and web pages.</summary>
public interface IShellService
{
    /// <summary>Opens <paramref name="folder"/> in the file manager, with <paramref name="file"/> selected where the platform can.</summary>
    void RevealInFolder(string folder, string? file);

    /// <summary>Opens <paramref name="path"/> with its default app.</summary>
    void OpenFile(string path);

    /// <summary>Opens <paramref name="url"/> in the browser.</summary>
    void OpenUrl(string url);
}
