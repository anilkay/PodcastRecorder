using System.Text;
using PodcastRecorder.Audio.Sources;
using PodcastRecorder.Speech;

namespace PodcastRecorder.Video;

/// <summary>What is already known about a recording: its name, cover and, if it was transcribed, its words.</summary>
public static class VideoSource
{
    public static TimeSpan Length(string audioPath)
    {
        using var audio = AudioFiles.Open(audioPath);
        return audio.TotalTime;
    }

    /// <summary>The title and cover from "Dosya bilgileri"; the file name when there is no title.</summary>
    public static (string Title, byte[]? Cover) Describe(string audioPath)
    {
        var name = Path.GetFileNameWithoutExtension(audioPath);
        try
        {
            using var file = TagLib.File.Create(audioPath);
            var title = string.IsNullOrWhiteSpace(file.Tag.Title) ? name : file.Tag.Title.Trim();
            return (title, file.Tag.Pictures.FirstOrDefault()?.Data.Data);
        }
        catch (Exception ex) when (ex is TagLib.CorruptFileException or TagLib.UnsupportedFormatException or IOException or UnauthorizedAccessException)
        {
            return (name, null);
        }
    }

    /// <summary>
    /// The .srt next to the recording, if it is newer than the recording: no need to listen twice,
    /// and corrections made to it by hand show up in the video.
    /// </summary>
    public static Transcript? SavedTranscript(string audioPath)
    {
        var srt = Path.ChangeExtension(audioPath, ".srt");
        if (!File.Exists(srt) || File.GetLastWriteTimeUtc(srt) < File.GetLastWriteTimeUtc(audioPath)) return null;
        var transcript = Sentences.ParseSrt(File.ReadAllText(srt));
        return transcript.Segments.Count > 0 ? transcript : null;
    }

    /// <summary>Keeps a new transcript for next time, without replacing one that is there.</summary>
    public static async Task KeepAsync(Transcript transcript, string audioPath, CancellationToken cancellationToken)
    {
        var srt = Path.ChangeExtension(audioPath, ".srt");
        if (transcript.Segments.Count == 0 || File.Exists(srt)) return;
        try
        {
            if (File.Exists(Path.ChangeExtension(audioPath, ".txt"))) await File.WriteAllTextAsync(srt, transcript.ToSrt(), Encoding.UTF8, cancellationToken);
            else await transcript.SaveNextToAsync(audioPath, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Only a shortcut for next time; the video does not need it.
        }
    }
}
