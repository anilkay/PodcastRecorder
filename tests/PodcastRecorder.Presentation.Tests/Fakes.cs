using PodcastRecorder.App.Services;

namespace PodcastRecorder.Presentation.Tests;

public sealed class FakeFileDialogs : IFileDialogs
{
    public IReadOnlyList<string> AudioFiles { get; set; } = [];

    public string? Folder { get; set; }

    public string? Image { get; set; }

    public IReadOnlyList<string> PickAudioFiles(bool multiple) => AudioFiles;

    public string? PickFolder(string? initialFolder) => Folder;

    public string? PickImage() => Image;
}

public sealed class FakeShell : IShellService
{
    public List<(string Kind, string First, string? Second)> Calls { get; } = [];

    public void RevealInFolder(string folder, string? file) => Calls.Add(("RevealInFolder", folder, file));

    public void OpenFile(string path) => Calls.Add(("OpenFile", path, null));

    public void OpenUrl(string url) => Calls.Add(("OpenUrl", url, null));
}

public sealed class FakeTheme : IThemeService
{
    public List<AppTheme> Applied { get; } = [];

    public void Apply(AppTheme theme) => Applied.Add(theme);
}
