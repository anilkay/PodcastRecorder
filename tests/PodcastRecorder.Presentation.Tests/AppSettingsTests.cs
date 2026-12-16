using System.Text.Json;
using PodcastRecorder.App.Services;
using PodcastRecorder.Audio;
using PodcastRecorder.Audio.Masking;

namespace PodcastRecorder.Presentation.Tests;

public sealed class AppSettingsTests
{
    [Fact]
    public void Defaults_match_the_existing_settings()
    {
        var settings = new AppSettings();

        Assert.Equal("flac", settings.EncoderId);
        Assert.False(settings.NormalizeOnStop);
        Assert.True(settings.BackupRecording);
        Assert.Equal(AppTheme.System, settings.Theme);
        Assert.Equal(1, settings.MicrophoneVolume);
        Assert.Equal(0.8, settings.MusicVolume);
    }

    [Fact]
    public void Json_round_trip_keeps_the_fields()
    {
        var settings = new AppSettings
        {
            RecordingFolder = @"C:\Recordings",
            EncoderId = "mp3",
            NormalizeOnStop = true,
            RecordStems = true,
            BackupRecording = false,
            MasterVolume = 0.6,
            DuckLevelDb = -15,
            Theme = AppTheme.Dark,
            Language = "en",
            Playlist = ["one.mp3", "two.flac"],
            Microphones = [new MicrophoneSettings { DeviceId = "mic-1", Volume = 0.7, MonitorEnabled = true, Mask = VoiceMaskStyle.Robot }],
            Edit = new EditSettings { SilenceThresholdDb = -35, DetectRepeats = false, BreathAction = "cut" },
            Tags = new RecordingTagsSettings { Artist = "Host", NextEpisode = 12 },
        };

        var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true });
        var loaded = JsonSerializer.Deserialize<AppSettings>(json)!;

        Assert.Equal(settings.RecordingFolder, loaded.RecordingFolder);
        Assert.Equal(settings.EncoderId, loaded.EncoderId);
        Assert.Equal(settings.NormalizeOnStop, loaded.NormalizeOnStop);
        Assert.Equal(settings.RecordStems, loaded.RecordStems);
        Assert.Equal(settings.BackupRecording, loaded.BackupRecording);
        Assert.Equal(settings.MasterVolume, loaded.MasterVolume);
        Assert.Equal(settings.DuckLevelDb, loaded.DuckLevelDb);
        Assert.Equal(settings.Theme, loaded.Theme);
        Assert.Equal(settings.Language, loaded.Language);
        Assert.Equal(settings.Playlist, loaded.Playlist);
        var microphone = Assert.Single(loaded.Microphones);
        Assert.Equal("mic-1", microphone.DeviceId);
        Assert.Equal(0.7, microphone.Volume);
        Assert.True(microphone.MonitorEnabled);
        Assert.Equal(VoiceMaskStyle.Robot, microphone.Mask);
        Assert.Equal(settings.Edit.SilenceThresholdDb, loaded.Edit.SilenceThresholdDb);
        Assert.Equal(settings.Edit.DetectRepeats, loaded.Edit.DetectRepeats);
        Assert.Equal(settings.Edit.BreathAction, loaded.Edit.BreathAction);
        Assert.Equal(settings.Tags.Artist, loaded.Tags.Artist);
        Assert.Equal(settings.Tags.NextEpisode, loaded.Tags.NextEpisode);
    }
}
