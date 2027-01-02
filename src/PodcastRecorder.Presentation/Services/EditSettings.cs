using System.Text.Json.Serialization;
using PodcastRecorder.Audio.Masking;
using PodcastRecorder.Speech.Fillers;

namespace PodcastRecorder.App.Services;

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

    /// <summary>Automatic edit: find and fix the faults of a poor microphone (hum, rumble, muffled or boomy tone, loud noise).</summary>
    public bool RepairVoice { get; set; } = true;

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
