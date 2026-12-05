using System.IO;
using System.Text.Json.Serialization;
using PodcastRecorder.Audio;
using PodcastRecorder.Audio.Masking;
using PodcastRecorder.Speech.Fillers;
using PodcastRecorder.Speech.Providers;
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

public sealed class JingleBankSettings
{
    public string Name { get; set; } = "";

    public int Rows { get; set; } = 4;

    public int Columns { get; set; } = 4;

    public List<JingleSlot> Slots { get; set; } = [];
}

/// <summary>Speech to text and text to speech services. Keys are encrypted for the current Windows user.</summary>
public sealed class AiSettings
{
    public string TranscriptionProvider { get; set; } = SpeechProviders.LocalWhisper;

    public string SynthesisProvider { get; set; } = SpeechProviders.Windows;

    /// <summary>ISO code such as "tr"; empty lets the service detect it.</summary>
    public string Language { get; set; } = "tr";

    public bool TranscribeOnStop { get; set; }

    public string WhisperModel { get; set; } = "base";

    public string OpenAiBaseUrl { get; set; } = OpenAiEndpoint.DefaultOpenAiUrl;

    public string? OpenAiProtectedKey { get; set; }

    public string OpenAiTranscriptionModel { get; set; } = "whisper-1";

    public string OpenAiSpeechModel { get; set; } = "gpt-4o-mini-tts";

    public string AzureOpenAiEndpoint { get; set; } = "";

    public string? AzureOpenAiProtectedKey { get; set; }

    public string AzureOpenAiTranscriptionDeployment { get; set; } = "whisper";

    public string AzureOpenAiSpeechDeployment { get; set; } = "gpt-4o-mini-tts";

    public string AzureSpeechRegion { get; set; } = "westeurope";

    public string? AzureSpeechProtectedKey { get; set; }

    /// <summary>Last voice used with each synthesis provider.</summary>
    public Dictionary<string, string> Voices { get; set; } = [];
}

/// <summary>The "Düzenle" tab: how silences and fillers are found and the edit is written.</summary>
public sealed class EditSettings
{
    public double SilenceThresholdDb { get; set; } = -40;

    public double MinimumSilenceSeconds { get; set; } = 0.8;

    public double KeptGapSeconds { get; set; } = 0.3;

    public bool DetectFillers { get; set; } = true;

    /// <summary>Comma-separated; compared with repeated letters folded ("eee" also finds "ee" and "eeeee").</summary>
    public string FillerWords { get; set; } = string.Join(", ", FillerMatcher.DefaultWords);

    /// <summary>Format of the edited copy, the last one used; empty means WAV for WAV recordings, otherwise FLAC.</summary>
    public string? EncoderId { get; set; }

    /// <summary>Also edit the separate tracks of a multitrack recording.</summary>
    public bool IncludeStems { get; set; } = true;

    /// <summary>Clean the edited copy with RNNoise.</summary>
    public bool ReduceNoise { get; set; }

    /// <summary>How the voice in the edited copy and in the automatic edit is disguised; null leaves it as it is.</summary>
    public VoiceMaskStyle? Mask { get; set; }

    /// <summary>On/off from 0.0.18; read once and moved into <see cref="Mask"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool MaskVoice { get; set; }

    /// <summary>Also find phrases said twice in a row and words started over (needs Whisper).</summary>
    public bool DetectRepeats { get; set; } = true;

    /// <summary>What happens to breaths between words: "off", "reduce" (turned down by <see cref="BreathReduceDb"/>) or "cut".</summary>
    public string BreathAction { get; set; } = "reduce";

    /// <summary>How far a reduced breath is turned down, in dB (negative).</summary>
    public double BreathReduceDb { get; set; } = PodcastRecorder.Audio.Editing.BreathDetector.DefaultReduceDb;

    /// <summary>Automatic edit: bring the speech to the loudness of <see cref="LoudnessPreset"/>.</summary>
    public bool NormalizeLoudness { get; set; } = true;

    /// <summary>Automatic edit: id of the loudness preset (youtube, spotify, apple, ebu-r128, custom); empty means Apple Podcasts, -16 LUFS.</summary>
    public string? LoudnessPreset { get; set; }

    /// <summary>Automatic edit: the loudness of the custom preset, in LUFS.</summary>
    public double CustomLufs { get; set; } = -16;

    /// <summary>Automatic edit: raise quiet passages and lower loud ones.</summary>
    public bool LevelVoice { get; set; } = true;

    /// <summary>Run the automatic edit by itself as soon as a recording is finished.</summary>
    public bool AutoEditOnStop { get; set; }

    /// <summary>Automatic edit: music put before the recording.</summary>
    public string? IntroPath { get; set; }

    /// <summary>Automatic edit: music put after the recording.</summary>
    public string? OutroPath { get; set; }

    /// <summary>Format of the file the automatic edit writes; empty means MP3.</summary>
    public string? AutoEncoderId { get; set; }
}

/// <summary>
/// File information that stays the same from episode to episode, plus the next episode number.
/// Title, year and description are per recording and not kept.
/// </summary>
public sealed class RecordingTagsSettings
{
    public string Artist { get; set; } = "";

    public string Album { get; set; } = "";

    public string Genre { get; set; } = "Podcast";

    public string? CoverImagePath { get; set; }

    public uint NextEpisode { get; set; } = 1;
}

public sealed class MicrophoneSettings
{
    public string DeviceId { get; set; } = "";

    public double Volume { get; set; } = 1;

    public bool MonitorEnabled { get; set; }

    /// <summary>How the voice on this microphone is disguised; null when it is not.</summary>
    public VoiceMaskStyle? Mask { get; set; }

    /// <summary>On/off from 0.0.18, when one style was shared by every microphone; read once and moved into <see cref="Mask"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Masked { get; set; }
}

/// <summary>The Icecast server to stream to. The password is kept encrypted for the Windows user.</summary>
public sealed class LiveStreamSettings
{
    public string Host { get; set; } = "";

    public int Port { get; set; } = 8000;

    public string Mount { get; set; } = Loc.T("Default_Mount");

    public string User { get; set; } = "source";

    /// <summary>DPAPI-protected password (see <see cref="Secrets"/>); never stored as plain text.</summary>
    public string? ProtectedPassword { get; set; }

    public int BitrateKbps { get; set; } = 128;

    public string StreamName { get; set; } = "";

    public bool PanelExpanded { get; set; } = true;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(Host) && ProtectedPassword is not null;
}

public sealed class JingleSlot
{
    public int Index { get; set; }

    public string FilePath { get; set; } = "";
}
