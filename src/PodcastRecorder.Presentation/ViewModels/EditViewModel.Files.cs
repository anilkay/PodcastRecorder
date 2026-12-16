using System.Globalization;
using System.IO;
using PodcastRecorder.Audio.Editing;
using PodcastRecorder.Audio.Recording;
using PodcastRecorder.Audio.Sources;

namespace PodcastRecorder.App.ViewModels;

public partial class EditViewModel
{
    /// <summary>The saved choice, else the recording's own format (WAV, FLAC), else lossless FLAC.</summary>
    private EncoderOption DefaultEncoder(string? path)
    {
        if (_settings.EncoderId is { } saved && Encoders.FirstOrDefault(e => e.Id == saved) is { } option) return option;
        var id = Path.GetExtension(path ?? "").ToLowerInvariant() == ".wav" ? "wav" : "flac";
        return EncoderCatalog.Find(id);
    }

    /// <summary>The newest recording in the folder that is not itself an edit.</summary>
    internal static string? LatestRecording(string folder)
    {
        if (!Directory.Exists(folder)) return null;
        return new DirectoryInfo(folder).EnumerateFiles()
            .Where(f => AudioFiles.IsSupported(f.Name) && !IsEdit(f.Name) && !f.Name.Contains(".tmp.", StringComparison.Ordinal)
                && !f.Name.EndsWith(".kayit.wav", StringComparison.Ordinal))
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .FirstOrDefault()?.FullName;
    }

    /// <summary>
    /// The tracks of a multitrack recording: the files in the folder named after it plus a suffix
    /// ("podcast-… izler", or "… tracks" when recorded in English).
    /// </summary>
    internal static IReadOnlyList<string> FindStems(string recording)
    {
        var folder = Path.GetDirectoryName(recording);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return [];
        var name = Path.GetFileNameWithoutExtension(recording);
        var stems = Directory.EnumerateDirectories(folder, name + " *").FirstOrDefault();
        if (stems is null) return [];
        return Directory.EnumerateFiles(stems)
            .Where(f => AudioFiles.IsSupported(f) && !IsEdit(f))
            .Order(StringComparer.CurrentCulture)
            .ToList();
    }

    private static bool IsEdit(string path) =>
        Path.GetFileNameWithoutExtension(path) is var name
        && (name.Contains(EditExporter.Suffix, StringComparison.Ordinal) || name.Contains(EpisodeMaster.Suffix, StringComparison.Ordinal));

    /// <summary>"1:02:03.4" or "02:03.4".</summary>
    internal static string FormatTime(TimeSpan time) =>
        time.ToString(time.TotalHours >= 1 ? @"h\:mm\:ss\.f" : @"mm\:ss\.f", CultureInfo.InvariantCulture);
}
