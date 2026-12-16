using System.Text.Json.Serialization;
using PodcastRecorder.Audio.Masking;

namespace PodcastRecorder.App.Services;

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
