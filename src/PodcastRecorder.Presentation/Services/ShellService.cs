using System.Diagnostics;

namespace PodcastRecorder.App.Services;

public sealed class ShellService : IShellService
{
    public void RevealInFolder(string folder, string? file)
    {
        if (OperatingSystem.IsWindows())
        {
            var target = file is not null ? $"/select,\"{file}\"" : $"\"{folder}\"";
            Process.Start(new ProcessStartInfo("explorer.exe", target) { UseShellExecute = true });
        }
        else if (OperatingSystem.IsMacOS())
        {
            Process.Start("open", file is not null ? ["-R", file] : [folder]);
        }
        else
        {
            Process.Start("xdg-open", [folder]);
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
            else if (OperatingSystem.IsMacOS()) Process.Start("open", [url]);
            else Process.Start("xdg-open", [url]);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // No browser registered; nothing useful to do.
        }
    }
}
