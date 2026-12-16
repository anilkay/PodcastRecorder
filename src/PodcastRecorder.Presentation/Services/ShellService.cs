using System.Diagnostics;
using System.IO;

namespace PodcastRecorder.App.Services;

public sealed class ShellService : IShellService
{
    private static readonly string ExplorerPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    private const string OpenPath = "/usr/bin/open";

    // xdg-open is not in /usr/bin everywhere (NixOS, Guix, Homebrew on Linux): look it up on PATH once,
    // keeping only absolute PATH entries, and fall back to the usual place.
    private static readonly Lazy<string> XdgOpen = new(() =>
        FindOnPath("xdg-open", Environment.GetEnvironmentVariable("PATH")) ?? "/usr/bin/xdg-open");

    public void RevealInFolder(string folder, string? file)
    {
        if (OperatingSystem.IsWindows())
        {
            var target = file is not null ? $"/select,\"{file}\"" : $"\"{folder}\"";
            Process.Start(new ProcessStartInfo(ExplorerPath, target) { UseShellExecute = true });
        }
        else if (OperatingSystem.IsMacOS())
        {
            Process.Start(OpenPath, file is not null ? ["-R", file] : [folder]);
        }
        else
        {
            Process.Start(XdgOpen.Value, [folder]);
        }
    }

    public void OpenFile(string path)
    {
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    }

    public void OpenUrl(string url)
    {
        try
        {
            if (OperatingSystem.IsWindows()) Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            else if (OperatingSystem.IsMacOS()) Process.Start(OpenPath, [url]);
            else Process.Start(XdgOpen.Value, [url]);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // No browser registered; nothing useful to do.
        }
    }

    /// <summary>The first file called <paramref name="name"/> in an absolute directory of <paramref name="path"/>, or null.</summary>
    internal static string? FindOnPath(string name, string? path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Path.IsPathRooted(dir)) continue;
            var candidate = Path.Combine(dir, name);
            if (File.Exists(candidate)) return candidate;
        }

        return null;
    }
}
