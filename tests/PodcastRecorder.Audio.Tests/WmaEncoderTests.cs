using NAudio.Wave;
using PodcastRecorder.Audio.Editing;
using PodcastRecorder.Audio.Recording;

namespace PodcastRecorder.Audio.Tests;

public class WmaEncoderTests
{
    [Fact]
    public async Task Wma_encoder_writes_a_readable_file_and_removes_the_temporary_wav()
    {
        if (!OperatingSystem.IsWindows()) return;
        var folder = Directory.CreateTempSubdirectory("podcastrecorder-");
        try
        {
            var path = Path.Combine(folder.FullName, "episode.wma");
            var recorder = new Recorder();
            recorder.Start(path, new WmaEncoder(128));
            recorder.Write(Enumerable.Repeat(0.25f, AudioFormat.SampleRate * AudioFormat.Channels).ToArray());
            await recorder.StopAsync();

            Assert.Equal([path], Directory.GetFiles(folder.FullName));
            using var reader = new MediaFoundationReader(path);
            Assert.Equal(AudioFormat.SampleRate, reader.WaveFormat.SampleRate);
            Assert.Equal(2, reader.WaveFormat.Channels);
            Assert.InRange(reader.TotalTime.TotalSeconds, 0.9, 1.2);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Wma_recording_started_on_the_ui_thread_can_be_closed_in_the_background()
    {
        // The app opens the encoder on the WPF (STA) thread and closes it on the thread pool (MTA).
        if (!OperatingSystem.IsWindows()) return;
        var folder = Directory.CreateTempSubdirectory("podcastrecorder-");
        try
        {
            var path = Path.Combine(folder.FullName, "episode.wma");
            var recorder = new Recorder();
            var ui = new Thread(() =>
            {
                recorder.Start(path, new WmaEncoder(128));
                recorder.Write(new float[AudioFormat.SampleRate * AudioFormat.Channels]);
            });
            ui.SetApartmentState(ApartmentState.STA);
            ui.Start();
            ui.Join();

            await Task.Run(recorder.StopAsync);

            Assert.True(new FileInfo(path).Length > 0);
            Assert.Equal([path], Directory.GetFiles(folder.FullName));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void Catalog_offers_wma_only_on_windows()
    {
        Assert.Equal(OperatingSystem.IsWindows(), EncoderCatalog.All.Any(o => o.Id == "wma-192"));
        if (OperatingSystem.IsWindows()) Assert.Equal(".wma", EncoderCatalog.Find("wma-192").Create().FileExtension);
    }

    [Fact]
    public void KeepWav_avoids_overwriting_existing_wav_and_deletes_partial_target()
    {
        var folder = Directory.CreateTempSubdirectory("podcastrecorder-");
        try
        {
            var existingWav = Path.Combine(folder.FullName, "episode.wav");
            var target = Path.Combine(folder.FullName, "episode.m4a");
            var tempWav = target + ".kayit.wav";
            File.WriteAllText(existingWav, "existing");
            File.WriteAllText(target, "corrupt-m4a");
            File.WriteAllText(tempWav, "recorded-audio");

            var kept = ConversionFallback.KeepWav(tempWav, target);

            Assert.Equal(Path.Combine(folder.FullName, "episode (2).wav"), kept);
            Assert.Equal("existing", File.ReadAllText(existingWav));
            Assert.Equal("recorded-audio", File.ReadAllText(kept));
            Assert.False(File.Exists(target));
            Assert.False(File.Exists(tempWav));
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    [Fact]
    public void Canceling_export_cancels_encoder_before_dispose()
    {
        using var source = Synth.Tone(1).WriteTemp();
        using var output = new TempFile(".m4a");
        var spy = new SpyCancelEncoder();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            EditExporter.ExportTrack(
                new EditTrack(source.Path, new RecordingTarget(output.Path, spy)),
                [],
                TimeSpan.FromMilliseconds(15),
                cancellationToken: cts.Token));

        Assert.Equal(["Open", "Cancel", "Dispose"], spy.Calls);
    }

    [Fact]
    public void Canceling_m4a_and_wma_encoders_deletes_temporary_wav_without_converting()
    {
        if (!OperatingSystem.IsWindows()) return;
        var folder = Directory.CreateTempSubdirectory("podcastrecorder-");
        try
        {
            foreach (IAudioEncoder encoder in new IAudioEncoder[] { new M4aEncoder(128), new WmaEncoder(128) })
            {
                var path = Path.Combine(folder.FullName, "episode" + encoder.FileExtension);
                encoder.Open(path, AudioFormat.Mix);
                encoder.Write(new float[960], 0, 960);
                encoder.Cancel();
                encoder.Dispose();

                Assert.False(File.Exists(path));
                Assert.False(File.Exists(path + ".kayit.wav"));
            }
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private sealed class SpyCancelEncoder : IAudioEncoder
    {
        public List<string> Calls { get; } = [];

        public string FileExtension => ".m4a";

        public void Open(string path, WaveFormat inputFormat) => Calls.Add("Open");

        public void Write(float[] samples, int offset, int count) => Calls.Add("Write");

        public void Cancel() => Calls.Add("Cancel");

        public void Dispose() => Calls.Add("Dispose");
    }
}
