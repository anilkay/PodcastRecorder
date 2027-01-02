using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using NAudio.Wave;
using PodcastRecorder.Audio.Sources;
using SkiaSharp;

namespace PodcastRecorder.Video;

/// <summary>Everything the video shows.</summary>
/// <param name="Cover">A JPEG or PNG for the opening; null draws a microphone.</param>
public sealed record VideoPlan(string Title, TimeSpan Length, IReadOnlyList<VideoScene> Scenes, IReadOnlyList<Sentence> Captions, byte[]? Cover = null);

/// <summary>Draws the frames of a <see cref="VideoPlan"/> and has ffmpeg put them in an MP4 with the recording's sound.</summary>
public static class VideoExporter
{
    public const string Suffix = "_video";
    public const int FramesPerSecond = 25;
    private const int Bands = 56;

    /// <summary>The H.264 encoders worth using, best first; which ones exist depends on the ffmpeg build.</summary>
    private static readonly string[] Encoders = ["libx264", "h264_videotoolbox", "h264_mf", "libopenh264"];

    /// <summary>Throws with what to install when there is no ffmpeg (or none that writes H.264), before any long work.</summary>
    /// <returns>The encoder to use.</returns>
    public static string FindEncoder()
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(FfmpegDecoder.Ffmpeg)
            {
                ArgumentList = { "-v", "quiet", "-hide_banner", "-encoders" },
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            }) ?? throw new InvalidOperationException();
            var names = process.StandardOutput.ReadToEnd().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ToHashSet();
            process.WaitForExit();
            return Encoders.FirstOrDefault(names.Contains) ?? throw new NotSupportedException(Texts.Get("Video_NoH264"));
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            string install;
            if (OperatingSystem.IsWindows()) install = "winget install Gyan.FFmpeg";
            else if (OperatingSystem.IsMacOS()) install = "brew install ffmpeg";
            else install = "sudo apt install ffmpeg";
            throw new NotSupportedException(Texts.Format("Video_NoFfmpeg", install), ex);
        }
    }

    public static Task ExportAsync(VideoPlan plan, string audioPath, string outputPath, int width, int height,
        IProgress<double>? progress = null, CancellationToken cancellationToken = default) =>
        // One thread from start to end: Media Foundation readers stay with the thread that made them.
        Task.Run(() => Export(plan, audioPath, outputPath, width, height, progress, cancellationToken), cancellationToken);

    private static void Export(VideoPlan plan, string audioPath, string outputPath, int width, int height, IProgress<double>? progress, CancellationToken token)
    {
        var encoder = FindEncoder();
        // Written under another name, so a failed or cancelled video leaves no broken file.
        var partial = outputPath + ".part";
        using var process = Process.Start(Arguments(plan, audioPath, partial, width, height, encoder))
            ?? throw new NotSupportedException(Texts.Get("Video_NoH264"));
        var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            using (token.Register(() => Kill(process)))
            {
                try
                {
                    WriteFrames(plan, audioPath, process.StandardInput.BaseStream, width, height, progress, token);
                    process.StandardInput.Close();
                }
                catch (IOException) when (!token.IsCancellationRequested)
                {
                    // ffmpeg went away; its own message below says why.
                    Kill(process);
                    process.WaitForExit();
                    throw new InvalidDataException(Texts.Format("Video_EncodeFailed", errors.GetAwaiter().GetResult().Trim()));
                }
                catch (IOException)
                {
                    token.ThrowIfCancellationRequested();
                }

                process.WaitForExit();
            }

            token.ThrowIfCancellationRequested();
            if (process.ExitCode != 0) throw new InvalidDataException(Texts.Format("Video_EncodeFailed", errors.GetAwaiter().GetResult().Trim()));
            File.Move(partial, outputPath);
            progress?.Report(1);
        }
        catch
        {
            Kill(process);
            process.WaitForExit();
            DeletePartial(partial);
            throw;
        }
    }

    private static ProcessStartInfo Arguments(VideoPlan plan, string audioPath, string output, int width, int height, string encoder)
    {
        var start = new ProcessStartInfo(FfmpegDecoder.Ffmpeg)
        {
            RedirectStandardInput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        var rate = FramesPerSecond.ToString(CultureInfo.InvariantCulture);
        string[] quality = encoder == "libx264" ? ["-preset", "veryfast", "-crf", "21"] : ["-b:v", "6M"];
        string[] arguments =
        [
            "-v", "error", "-y",
            "-f", "rawvideo", "-pix_fmt", "bgra", "-s", $"{width}x{height}", "-r", rate, "-i", "pipe:0",
            "-i", Path.GetFullPath(audioPath),
            // The cover picture inside an audio file counts as a video stream: take only its sound.
            "-map", "0:v:0", "-map", "1:a:0", "-map_metadata", "1",
            "-vf", "scale=out_color_matrix=bt709:out_range=tv,format=yuv420p",
            "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709",
            "-c:v", encoder, .. quality, "-g", (FramesPerSecond * 4).ToString(CultureInfo.InvariantCulture),
            "-c:a", "aac", "-b:a", "192k", "-ar", "48000",
            "-metadata", "title=" + plan.Title, "-movflags", "+faststart", "-f", "mp4", output,
        ];
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        return start;
    }

    private static void WriteFrames(VideoPlan plan, string audioPath, Stream output, int width, int height, IProgress<double>? progress, CancellationToken token)
    {
        using var audio = AudioFiles.Open(audioPath);
        var spectrum = new SpectrumAnalyzer(audio.ToSampleProvider(), Bands);
        using var renderer = new SceneRenderer(plan, width, height);
        int frames = Math.Max((int)Math.Ceiling(plan.Length.TotalSeconds * FramesPerSecond), 1);
        var info = new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul);

        // One picture is drawn while the one before it goes down the pipe.
        byte[][] buffers = [new byte[info.BytesSize], new byte[info.BytesSize]];
        var pins = buffers.Select(b => GCHandle.Alloc(b, GCHandleType.Pinned)).ToArray();
        var surfaces = pins.Select(p => SKSurface.Create(info, p.AddrOfPinnedObject(), info.RowBytes)).ToArray();
        var writing = Task.CompletedTask;
        try
        {
            for (int i = 0; i < frames; i++)
            {
                token.ThrowIfCancellationRequested();
                var time = TimeSpan.FromSeconds(i / (double)FramesPerSecond);
                spectrum.AdvanceTo(time);
                var surface = surfaces[i % 2];
                renderer.Draw(surface.Canvas, time, spectrum.Bands, spectrum.Level);
                surface.Flush();
                writing.GetAwaiter().GetResult();
                var buffer = buffers[i % 2];
                writing = Task.Run(() => output.Write(buffer, 0, buffer.Length), CancellationToken.None);
                if (i % FramesPerSecond == 0) progress?.Report(i / (double)frames);
            }

            writing.GetAwaiter().GetResult();
        }
        finally
        {
            // The buffers must outlive a write still running; ffmpeg reads on or is killed, so it ends.
            try
            {
                writing.Wait(CancellationToken.None);
            }
            catch (AggregateException)
            {
                // Already on its way up, or of no interest after a cancel.
            }

            foreach (var surface in surfaces) surface.Dispose();
            foreach (var pin in pins) pin.Free();
        }
    }

    /// <summary>A file that cannot be deleted must not hide why the video failed.</summary>
    private static void DeletePartial(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Left behind, under a name that is not taken for a video.
        }
    }

    private static void Kill(Process process)
    {
        try
        {
            if (!process.HasExited) process.Kill();
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // It ended by itself in the meantime.
        }
    }
}
