using PodcastRecorder.App.Services;

namespace PodcastRecorder.Presentation.Tests;

public sealed class ShellServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "shell-" + Guid.NewGuid().ToString("N"));

    public ShellServiceTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "empty"));
        Directory.CreateDirectory(Path.Combine(_root, "bin"));
        File.WriteAllText(Path.Combine(_root, "bin", "xdg-open"), "");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void FindOnPath_returns_the_first_absolute_match()
    {
        var path = string.Join(Path.PathSeparator, Path.Combine(_root, "empty"), Path.Combine(_root, "bin"));

        Assert.Equal(Path.Combine(_root, "bin", "xdg-open"), ShellService.FindOnPath("xdg-open", path));
    }

    [Fact]
    public void FindOnPath_skips_relative_entries()
    {
        // A directory under the working directory, so the relative path works even when
        // the temp folder is on another drive (GetRelativePath then returns an absolute path).
        var relative = "shell-rel-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(relative);
        try
        {
            File.WriteAllText(Path.Combine(relative, "xdg-open"), "");

            Assert.Null(ShellService.FindOnPath("xdg-open", relative));
        }
        finally
        {
            Directory.Delete(relative, recursive: true);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void FindOnPath_without_a_path_finds_nothing(string? path) =>
        Assert.Null(ShellService.FindOnPath("xdg-open", path));
}
