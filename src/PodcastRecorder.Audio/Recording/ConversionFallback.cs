using System.Runtime.InteropServices;
using NAudio.MediaFoundation;

namespace PodcastRecorder.Audio.Recording;

internal static class ConversionFallback
{
    public static void ReleaseMediaType(MediaType mediaType)
    {
        if (OperatingSystem.IsWindows() && Marshal.IsComObject(mediaType.MediaFoundationObject))
        {
            Marshal.ReleaseComObject(mediaType.MediaFoundationObject);
        }
    }

    public static void TryDelete(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort: the caller is already reporting the conversion failure.
        }
    }

    public static string KeepWav(string wavPath, string targetPath)
    {
        TryDelete(targetPath);
        if (!File.Exists(wavPath)) return wavPath;

        var folder = Path.GetDirectoryName(targetPath) ?? "";
        var stem = Path.GetFileNameWithoutExtension(targetPath);
        int n = 1;
        while (true)
        {
            var candidate = n == 1
                ? Path.Combine(folder, $"{stem}.wav")
                : Path.Combine(folder, $"{stem} ({n}).wav");
            try
            {
                File.Move(wavPath, candidate, overwrite: false);
                return candidate;
            }
            catch (IOException) when (File.Exists(candidate))
            {
                // Another writer took that name; try the next one.
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return wavPath;
            }

            n++;
        }
    }
}
