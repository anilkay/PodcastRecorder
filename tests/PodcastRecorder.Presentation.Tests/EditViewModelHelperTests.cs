using PodcastRecorder.App.ViewModels;
using PodcastRecorder.Audio.Editing;

namespace PodcastRecorder.Presentation.Tests;

public sealed class EditViewModelHelperTests
{
    [Fact]
    public void Deduplicate_drops_fillers_and_repeats_inside_a_silence()
    {
        var silence = new CutRegion(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20), CutKind.Silence);
        var fillerInside = new CutRegion(TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(13), CutKind.Filler);
        var repeatInside = new CutRegion(TimeSpan.FromSeconds(14), TimeSpan.FromSeconds(15), CutKind.Repeat);
        var breath = new CutRegion(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(6), CutKind.Breath);
        var fillerOutside = new CutRegion(TimeSpan.FromSeconds(25), TimeSpan.FromSeconds(26), CutKind.Filler);

        var result = EditViewModel.Deduplicate([silence, fillerInside, repeatInside, breath, fillerOutside]);

        Assert.Equal([silence, breath, fillerOutside], result);
    }

    [Fact]
    public void Deduplicate_drops_a_filler_mostly_inside_a_repeat_but_keeps_separate_ones()
    {
        var repeat = new CutRegion(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(14), CutKind.Repeat);
        var fillerInside = new CutRegion(TimeSpan.FromSeconds(13), TimeSpan.FromSeconds(14.4), CutKind.Filler);
        var fillerOutside = new CutRegion(TimeSpan.FromSeconds(20), TimeSpan.FromSeconds(21), CutKind.Filler);

        var result = EditViewModel.Deduplicate([repeat, fillerInside, fillerOutside]);

        Assert.Equal([repeat, fillerOutside], result);
    }

    [Theory]
    [InlineData(0, "00:00.0")]
    [InlineData(59, "00:59.0")]
    [InlineData(61, "01:01.0")]
    [InlineData(3723.4, "1:02:03.4")]
    public void FormatTime_uses_minutes_or_hours(double seconds, string expected)
    {
        Assert.Equal(expected, EditViewModel.FormatTime(TimeSpan.FromSeconds(seconds)));
    }

    [Theory]
    [InlineData("clip.mp3", true)]
    [InlineData("clip.m4a", true)]
    [InlineData("clip.wma", true)]
    [InlineData("clip.ogg", true)]
    [InlineData("clip.opus", true)]
    [InlineData("clip.wav", false)]
    [InlineData("clip.flac", false)]
    public void IsLossy_recognizes_lossy_formats(string path, bool expected)
    {
        Assert.Equal(expected, EditViewModel.IsLossy(path));
    }

    [Fact]
    public void LatestRecording_ignores_edited_files_and_tmp_files()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var folder = directory.FullName;
            File.WriteAllBytes(Path.Combine(folder, "old.wav"), []);
            File.SetLastWriteTimeUtc(Path.Combine(folder, "old.wav"), new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc));

            var expected = Path.Combine(folder, "new.mp3");
            File.WriteAllBytes(expected, []);
            File.SetLastWriteTimeUtc(expected, new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc));

            foreach (var name in new[] { "new_duzenlenmis.wav", "new_yayin.mp3", "podcast.tmp.wav", "new.kayit.wav" })
            {
                var path = Path.Combine(folder, name);
                File.WriteAllBytes(path, []);
                File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 1, 13, 0, 0, DateTimeKind.Utc));
            }

            Assert.Equal(expected, EditViewModel.LatestRecording(folder));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void LatestRecording_returns_null_for_a_missing_folder()
    {
        Assert.Null(EditViewModel.LatestRecording(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
    }

    [Fact]
    public void FindStems_lists_supported_stems_and_skips_edited_ones()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var recording = Path.Combine(directory.FullName, "podcast-1.wav");
            File.WriteAllBytes(recording, []);
            var stems = Directory.CreateDirectory(Path.Combine(directory.FullName, "podcast-1 izler")).FullName;
            var a = Path.Combine(stems, "a.wav");
            var b = Path.Combine(stems, "b.flac");
            File.WriteAllBytes(a, []);
            File.WriteAllBytes(b, []);
            File.WriteAllBytes(Path.Combine(stems, "a_duzenlenmis.wav"), []);
            File.WriteAllBytes(Path.Combine(stems, "b_yayin.mp3"), []);

            var found = EditViewModel.FindStems(recording);

            Assert.Equal([a, b], found);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void FindStems_returns_empty_when_there_is_no_stem_folder()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var recording = Path.Combine(directory.FullName, "podcast-1.wav");
            File.WriteAllBytes(recording, []);

            Assert.Empty(EditViewModel.FindStems(recording));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
