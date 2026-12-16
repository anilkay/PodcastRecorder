using System.IO;
using System.Text.Json.Serialization;
using PodcastRecorder.Audio;
using PodcastRecorder.Audio.Masking;
using PodcastRecorder.App.Localization;

namespace PodcastRecorder.App.Services;

public sealed class AppSettings
{
    public List<MicrophoneSettings> Microphones { get; set; } = [];

    /// <summary>Single microphone from the first versions; read once and moved into <see cref="Microphones"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? InputDeviceId { get; set; }

    public string? OutputDeviceId { get; set; }

    /// <summary>
    /// The recording format. Lossless FLAC unless the user picks another: the automatic edit then
    /// writes the MP3 to publish from a clean original instead of compressing a second time.
    /// </summary>
    public string? EncoderId { get; set; } = "flac";

    public string RecordingFolder { get; set; } = Path.Combine(MusicFolder, Loc.T("Default_RecordingFolder"));

    /// <summary>The user's music folder; on Linux without an XDG music folder, ~/Music.</summary>
    public static string MusicFolder =>
        Environment.GetFolderPath(Environment.SpecialFolder.MyMusic) is { Length: > 0 } music
            ? music
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Music");

    public string? BrowseFolder { get; set; }

    public double MicrophoneVolume { get; set; } = 1;

    /// <summary>Also write every channel to its own file.</summary>
    public bool RecordStems { get; set; }

    /// <summary>Bring each finished recording to -16 LUFS.</summary>
    public bool NormalizeOnStop { get; set; }

    /// <summary>Write a small MP3 safety copy next to each recording, in case the app or computer stops mid-take.</summary>
    public bool BackupRecording { get; set; } = true;

    public double MusicVolume { get; set; } = 0.8;

    public double JingleVolume { get; set; } = 0.8;

    public double MasterVolume { get; set; } = 1;

    public double MonitorVolume { get; set; } = 1;

    public bool AutoAdvance { get; set; } = true;

    public double CrossfadeSeconds { get; set; } = 3;

    public bool DuckingEnabled { get; set; } = true;

    public double DuckLevelDb { get; set; } = -12;

    public DuckingMode DuckingMode { get; set; } = DuckingMode.WhileMicrophoneLive;

    public double VoiceThresholdDb { get; set; } = -40;

    public bool LimiterEnabled { get; set; } = true;

    /// <summary>Clean the microphones with RNNoise while recording.</summary>
    public bool NoiseReductionEnabled { get; set; }

    /// <summary>The mask style last picked; Ctrl+K switches every microphone between it and no mask.</summary>
    public VoiceMaskStyle VoiceMaskStyle { get; set; } = VoiceMaskStyle.Deep;

    public List<string> Playlist { get; set; } = [];

    public List<JingleBankSettings> JingleBanks { get; set; } = [];

    /// <summary>Single jingle grid from the first version; read once and moved into a bank.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<JingleSlot>? Jingles { get; set; }

    public LiveStreamSettings Live { get; set; } = new();

    public AiSettings Ai { get; set; } = new();

    public RecordingTagsSettings Tags { get; set; } = new();

    public EditSettings Edit { get; set; } = new();

    public AppTheme Theme { get; set; } = AppTheme.System;

    /// <summary>"system" (follow Windows), "tr" or "en".</summary>
    public string Language { get; set; } = Loc.System;

    /// <summary>Ask GitHub for a newer release at start-up; set to false in settings.json to never ask.</summary>
    public bool CheckForUpdates { get; set; } = true;

    /// <summary>The version whose "Yeni sürüm" bar was closed; it is not shown again, newer ones are.</summary>
    public string? DismissedUpdate { get; set; }
}
