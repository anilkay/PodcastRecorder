using System.Diagnostics;
using System.IO;

namespace PodcastRecorder.App.Services;

public sealed class ShellService : IShellService
{
    private static readonly string ExplorerPath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    private const string OpenPath = "/usr/bin/open";
    private const string XdgOpenPath = "/usr/bin/xdg-open";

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
            Process.Start(XdgOpenPath, [folder]);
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
            else Process.Start(XdgOpenPath, [url]);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // No browser registered; nothing useful to do.
        }
    }
}
