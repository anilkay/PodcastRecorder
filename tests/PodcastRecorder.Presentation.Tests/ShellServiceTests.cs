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
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, Path.Combine(_root, "bin"));

        Assert.Null(ShellService.FindOnPath("xdg-open", relative));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void FindOnPath_without_a_path_finds_nothing(string? path) =>
        Assert.Null(ShellService.FindOnPath("xdg-open", path));
}
