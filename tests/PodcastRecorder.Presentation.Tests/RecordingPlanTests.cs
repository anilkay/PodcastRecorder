using PodcastRecorder.App.Services;

namespace PodcastRecorder.Presentation.Tests;

public sealed class RecordingPlanTests
{
    private static readonly DateTime When = new(2026, 12, 16, 9, 5, 7, DateTimeKind.Local);

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void Create_builds_the_same_paths_as_before(bool normalizeOnStop, bool recordStems)
    {
        var folder = Path.Combine("recordings", "shows");
        const string extension = ".mp3";
        const string suffix = "izler";
        var name = "podcast-2026-12-16_09-05-07";

        var plan = RecordingPlan.Create(folder, When, extension, normalizeOnStop, recordStems, suffix);

        Assert.Equal(name, plan.Name);
        Assert.Equal(Path.Combine(folder, name + extension), plan.FinalPath);
        Assert.Equal(normalizeOnStop ? Path.Combine(folder, name + ".tmp.wav") : plan.FinalPath, plan.MixPath);
        Assert.Equal(normalizeOnStop, plan.NormalizeOnStop);
        Assert.Equal(recordStems ? Path.Combine(folder, name + " " + suffix) : null, plan.StemsFolder);
    }
}
