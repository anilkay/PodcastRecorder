using PodcastRecorder.App.ViewModels;

namespace PodcastRecorder.Presentation.Tests;

public sealed class ChannelStripTests
{
    [Theory]
    [InlineData(0.0, "-∞ dB")]
    [InlineData(1.0, "0 dB")]
    [InlineData(2.0, "+6.0 dB")]
    public void FormatGain_shows_the_volume_in_decibels(double volume, string expected)
    {
        Assert.Equal(expected, ChannelStripViewModel.FormatGain(volume));
    }
}
