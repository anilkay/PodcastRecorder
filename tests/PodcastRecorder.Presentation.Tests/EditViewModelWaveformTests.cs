using System.ComponentModel;
using PodcastRecorder.App.Services;
using PodcastRecorder.App.ViewModels;
using PodcastRecorder.Audio;
using PodcastRecorder.Audio.Sources;

namespace PodcastRecorder.Presentation.Tests;

public sealed class EditViewModelWaveformTests
{
    [Fact]
    public async Task Unreadable_recording_shows_waveform_failure_instead_of_empty_message()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "broken.wav");
            await File.WriteAllTextAsync(path, "not a wave file");
            using var vm = CreateViewModel();

            var idle = WaitForWaveform(vm);
            vm.SourcePath = path;
            await idle;

            Assert.True(vm.IsWaveformFailed);
            Assert.False(vm.IsWaveformEmpty);
            Assert.False(vm.IsWaveformLoading);
            Assert.False(vm.HasWaveform);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void No_recording_shows_the_empty_waveform_message()
    {
        using var vm = CreateViewModel();

        Assert.True(vm.IsWaveformEmpty);
        Assert.False(vm.IsWaveformFailed);
        Assert.False(vm.IsWaveformLoading);
    }

    [Fact]
    public async Task Valid_recording_loads_its_waveform()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "tone.wav");
            WriteWav(path, seconds: 0.5, sample: 16000);
            using var vm = CreateViewModel();

            var idle = WaitForWaveform(vm);
            vm.SourcePath = path;
            await idle;

            Assert.True(vm.HasWaveform);
            Assert.False(vm.IsWaveformFailed);
            Assert.False(vm.IsWaveformEmpty);
            Assert.True(vm.WaveformLength > TimeSpan.Zero);
            Assert.Contains(vm.WaveformPeaks, p => p > 0.4f);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static EditViewModel CreateViewModel() =>
        new(new EditSettings(),
            new EditViewModelSources(() => "", () => "", () => "en", () => true),
            new PreviewPlayer(), new FakeFileDialogs(), new FakeShell(), new SynchronizationContext());

    private static Task WaitForWaveform(EditViewModel vm)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(EditViewModel.IsWaveformLoading) && !vm.IsWaveformLoading)
            {
                done.TrySetResult(true);
            }
        }

        vm.PropertyChanged += OnChanged;
        _ = done.Task.ContinueWith(_ => vm.PropertyChanged -= OnChanged, TaskScheduler.Default);
        return done.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    private static void WriteWav(string path, double seconds, short sample)
    {
        int frames = (int)(AudioFormat.SampleRate * seconds);
        int dataBytes = frames * sizeof(short);
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write("RIFF"u8.ToArray());
        writer.Write(36 + dataBytes);
        writer.Write("WAVE"u8.ToArray());
        writer.Write("fmt "u8.ToArray());
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(AudioFormat.SampleRate);
        writer.Write(AudioFormat.SampleRate * sizeof(short));
        writer.Write((short)sizeof(short));
        writer.Write((short)16);
        writer.Write("data"u8.ToArray());
        writer.Write(dataBytes);
        for (int i = 0; i < frames; i++) writer.Write(sample);
    }
}
