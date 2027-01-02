using PodcastRecorder.App.Services;
using PodcastRecorder.App.ViewModels;

namespace PodcastRecorder.Presentation.Tests;

public class VideoViewModelTests
{
    private static VideoViewModel Create(VideoSettings settings) => new(settings,
        new VideoViewModelSources(() => SpeechProviders.LocalWhisper, () => "tr", () => throw new InvalidOperationException()), new FakeFileDialogs(), new FakeShell());

    [Fact]
    public void Settings_survive_a_round_trip()
    {
        using var first = Create(new VideoSettings());
        Assert.False(first.IsOnline);
        first.Planner = SpeechProviders.AzureOpenAi;
        first.Model = "benim-dagitimim";
        first.Shape = "tall";
        first.Captions = false;
        var saved = new VideoSettings();
        first.SaveTo(saved);

        using var second = Create(saved);
        Assert.True(second.IsOnline);
        Assert.Equal("benim-dagitimim", second.Model);
        Assert.Equal("tall", second.Shape);
        Assert.False(second.Captions);
        second.Planner = SpeechProviders.OpenAi;
        Assert.NotEqual("benim-dagitimim", second.Model);
    }

    [Fact]
    public void A_timeout_is_not_reported_as_canceled()
    {
        var timeout = new TaskCanceledException("timeout", new TimeoutException());
        Assert.NotEqual(VideoViewModel.FailureText(timeout, canceled: true), VideoViewModel.FailureText(timeout, canceled: false));
        Assert.Equal(PodcastRecorder.App.Localization.Loc.T("Video_Canceled"), VideoViewModel.FailureText(timeout, canceled: true));
    }

    [Fact]
    public void Unknown_settings_fall_back()
    {
        using var video = Create(new VideoSettings { Planner = "x", Shape = "y" });
        Assert.Equal(VideoPlannerOption.Local, video.Planner);
        Assert.Equal("wide", video.Shape);
    }

    [Fact]
    public async Task A_missing_recording_is_reported()
    {
        using var video = Create(new VideoSettings());
        Assert.False(video.CreateCommand.CanExecute(null));
        video.SourcePath = Path.Combine(Path.GetTempPath(), "yok-boyle-bir-kayit.wav");
        await video.CreateCommand.ExecuteAsync(null);
        Assert.Contains("yok-boyle-bir-kayit.wav", video.Status);
        Assert.False(video.IsBusy);
    }
}
