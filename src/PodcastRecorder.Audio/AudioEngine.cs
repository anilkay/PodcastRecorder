using NAudio.Wave;
using PodcastRecorder.Audio.Denoising;
using PodcastRecorder.Audio.Devices;
using PodcastRecorder.Audio.Masking;
using PodcastRecorder.Audio.Mixing;
using PodcastRecorder.Audio.Recording;
using PodcastRecorder.Audio.Sources;
using PodcastRecorder.Audio.Streaming;

namespace PodcastRecorder.Audio;

public enum DuckingMode
{
    /// <summary>Music stays down for as long as the on-air switch is on.</summary>
    WhileMicrophoneLive,

    /// <summary>Music dips only while someone is actually speaking into a live microphone.</summary>
    WhileSpeaking,
}

/// <summary>
/// Wires the sources, mixer, recorder and output device together. The output device's clock
/// drives everything: each buffer it asks for is mixed, recorded, streamed and played.
/// </summary>
public sealed class AudioEngine : IDisposable
{
    private static readonly TimeSpan MicrophoneSwitchTime = TimeSpan.FromMilliseconds(30);

    private readonly Dictionary<MixerChannel, ISampleProvider> _microphones = [];
    private readonly Dictionary<MixerChannel, DenoisedSource> _denoisers = [];
    private readonly Dictionary<MixerChannel, MaskedSource> _maskers = [];

    // Snapshot of the microphone channels for the audio thread, replaced on every change.
    private volatile MixerChannel[] _microphoneChannels = [];
    private IAudioOutput? _output;
    private bool _microphoneLive = true;
    private bool _duckingEnabled = true;
    private float _duckLevel = DecibelsToGain(-12);
    private DuckingMode _duckingMode = DuckingMode.WhileMicrophoneLive;
    private float _voiceThreshold = DecibelsToGain(-40);
    private int _voiceHoldFrames;
    private bool _voiceDucked;
    private bool _noiseReduction;
    private VoiceMaskStyle _maskStyle = VoiceMaskStyle.Deep;

    public AudioEngine(AudioFileOpener? opener = null)
    {
        Playlist = new PlaybackDeck(opener);
        Jingles = new JinglePlayer(opener);
        MusicChannel = new MixerChannel(Texts.Get("Channel_Music"), Playlist);
        JingleChannel = new MixerChannel(Texts.Get("Channel_Jingle"), Jingles);
        Mixer.Add(MusicChannel);
        Mixer.Add(JingleChannel);
        Bus = new OutputBus(Mixer, Recorder, [Live], AfterMix, Preview);
    }

    public AudioMixer Mixer { get; } = new();

    public Recorder Recorder { get; } = new();

    /// <summary>Sends the same program mix the recorder gets to an Icecast server.</summary>
    public LiveStreamer Live { get; } = new();

    public PlaybackDeck Playlist { get; }

    public JinglePlayer Jingles { get; }

    /// <summary>Edit previews: heard on the monitor output, never recorded or streamed.</summary>
    public PreviewPlayer Preview { get; } = new();

    public MixerChannel MusicChannel { get; }

    public MixerChannel JingleChannel { get; }

    /// <summary>The monitor output; reading from it also feeds the recorder.</summary>
    public OutputBus Bus { get; }

    public LoudnessMeter Loudness => Bus.Loudness;

    public bool IsOutputRunning => _output?.IsRunning == true;

    /// <summary>
    /// The on-air switch. Off silences every microphone; on opens them and, with ducking
    /// enabled, lowers the music underneath.
    /// </summary>
    public bool IsMicrophoneLive
    {
        get => _microphoneLive;
        set
        {
            _microphoneLive = value;
            foreach (var channel in _microphoneChannels)
            {
                channel.FadeTo(value ? 1f : 0f, MicrophoneSwitchTime);
            }

            UpdateDucking();
        }
    }

    public bool DuckingEnabled
    {
        get => _duckingEnabled;
        set
        {
            _duckingEnabled = value;
            UpdateDucking();
        }
    }

    /// <summary>Music level while the microphone is live, in dB (e.g. -12).</summary>
    public double DuckLevelDb
    {
        get => 20 * Math.Log10(_duckLevel);
        set
        {
            _duckLevel = DecibelsToGain(Math.Clamp(value, -60, 0));
            UpdateDucking();
        }
    }

    /// <summary>How long the music takes to dip and to come back.</summary>
    public TimeSpan DuckFadeTime { get; set; } = TimeSpan.FromMilliseconds(400);

    public DuckingMode DuckingMode
    {
        get => _duckingMode;
        set
        {
            _duckingMode = value;
            _voiceDucked = false;
            _voiceHoldFrames = 0;
            UpdateDucking();
        }
    }

    /// <summary>Microphone RMS level, in dBFS, above which speech is detected.</summary>
    public double VoiceThresholdDb
    {
        get => 20 * Math.Log10(_voiceThreshold);
        set => _voiceThreshold = DecibelsToGain(Math.Clamp(value, -70, 0));
    }

    /// <summary>How long the music stays down after the speaker stops.</summary>
    public TimeSpan VoiceHoldTime { get; set; } = TimeSpan.FromMilliseconds(700);

    /// <summary>Whether a microphone is currently above the voice threshold (with hold).</summary>
    public bool IsVoiceDetected => _voiceDucked;

    /// <summary>Whether RNNoise can run here; when not, <see cref="NoiseReductionEnabled"/> does nothing.</summary>
    public static bool IsNoiseReductionAvailable => NoiseSuppressor.IsAvailable;

    /// <summary>
    /// Cleans every microphone with RNNoise (hum, fans, keyboard) before it reaches the mix, the
    /// recording and the stream. Can be switched while on air; while on, microphones run a little behind.
    /// </summary>
    public bool NoiseReductionEnabled
    {
        get => _noiseReduction;
        set
        {
            _noiseReduction = value;
            foreach (var denoiser in _denoisers.Values) denoiser.Enabled = value;
        }
    }

    /// <summary>How masked microphones sound; can be changed while on air.</summary>
    public VoiceMaskStyle VoiceMaskStyle
    {
        get => _maskStyle;
        set
        {
            _maskStyle = value;
            foreach (var masker in _maskers.Values) masker.Masker.Style = value;
        }
    }

    /// <summary>Whether <paramref name="channel"/>'s voice is masked.</summary>
    public bool IsMasked(MixerChannel channel) => _maskers.TryGetValue(channel, out var masker) && masker.Masker.Enabled;

    /// <summary>
    /// Disguises (or stops disguising) one microphone's voice. It is masked before the mix, so the
    /// recording, its tracks, the backup, the stream and the headphones only ever get the masked voice.
    /// </summary>
    public void SetMasked(MixerChannel channel, bool masked)
    {
        if (_maskers.TryGetValue(channel, out var masker)) masker.Masker.Enabled = masked;
    }

    /// <summary>Raised when the output device stops, with the error if it failed.</summary>
    public event EventHandler<Exception?>? OutputStopped;

    /// <summary>
    /// Adds a microphone channel. Several can be added; the on-air switch controls them all.
    /// The engine owns the source and disposes it when the channel is removed.
    /// </summary>
    public MixerChannel AddMicrophone(ISampleProvider microphone, string name)
    {
        DenoisedSource? denoiser = CreateDenoiser(microphone);
        // Masked after the noise reduction: RNNoise is trained on natural voices.
        var masker = new MaskedSource((ISampleProvider?)denoiser ?? microphone, _maskStyle);
        var channel = new MixerChannel(name, masker, monitorEnabled: false);
        channel.FadeTo(_microphoneLive ? 1f : 0f, TimeSpan.Zero);
        _microphones[channel] = microphone;
        if (denoiser is not null) _denoisers[channel] = denoiser;
        _maskers[channel] = masker;
        _microphoneChannels = [.. _microphones.Keys];
        Mixer.Add(channel);
        if (microphone is IAudioInput device) device.Start();
        UpdateDucking();
        return channel;
    }

    /// <summary>RNNoise for a new microphone; null (the plain microphone) if it cannot run here.</summary>
    private DenoisedSource? CreateDenoiser(ISampleProvider microphone)
    {
        if (!IsNoiseReductionAvailable) return null;
        try
        {
            return new DenoisedSource(microphone, _noiseReduction);
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException or ArgumentException)
        {
            return null;
        }
    }

    public void RemoveMicrophone(MixerChannel channel)
    {
        Mixer.Remove(channel);
        if (_microphones.Remove(channel, out var microphone) && microphone is IDisposable disposable)
        {
            disposable.Dispose();
        }

        if (_denoisers.Remove(channel, out var denoiser)) denoiser.Dispose();
        _maskers.Remove(channel);
        _microphoneChannels = [.. _microphones.Keys];

        UpdateDucking();
    }

    /// <summary>Opens an output device on <paramref name="backend"/> and starts pulling the mix through it.</summary>
    public void StartOutput(IAudioBackend backend, string deviceId)
    {
        StopOutput();
        var output = backend.OpenOutput(deviceId, Bus);
        output.Stopped += (_, e) => OutputStopped?.Invoke(this, e);
        try
        {
            output.Start();
        }
        catch
        {
            // Not kept in _output yet, so nothing else would release the device.
            output.Dispose();
            throw;
        }

        _output = output;
    }

    public void StopOutput()
    {
        _output?.Stop();
        _output?.Dispose();
        _output = null;
    }

    private void UpdateDucking()
    {
        bool trigger = _duckingMode == DuckingMode.WhileMicrophoneLive || _voiceDucked;
        bool duck = _duckingEnabled && _microphoneLive && _microphoneChannels.Length > 0 && trigger;
        float target = duck ? _duckLevel : 1f;
        if (MusicChannel.FadeTarget != target) MusicChannel.FadeTo(target, DuckFadeTime);
    }

    /// <summary>Runs on the audio thread after every block to follow the speaker.</summary>
    private void AfterMix(int frames)
    {
        if (_duckingMode != DuckingMode.WhileSpeaking) return;

        bool speaking = false;
        if (_microphoneLive)
        {
            foreach (var channel in _microphoneChannels) speaking |= channel.LastBlockRms > _voiceThreshold;
        }

        if (speaking)
        {
            _voiceHoldFrames = (int)(VoiceHoldTime.TotalSeconds * AudioFormat.SampleRate);
        }
        else
        {
            _voiceHoldFrames = Math.Max(0, _voiceHoldFrames - frames);
        }

        bool ducked = _voiceHoldFrames > 0;
        if (ducked != _voiceDucked)
        {
            _voiceDucked = ducked;
            UpdateDucking();
        }
    }

    private static float DecibelsToGain(double db) => (float)Math.Pow(10, db / 20);

    public void Dispose()
    {
        StopOutput();
        Live.StopAsync().GetAwaiter().GetResult();
        Playlist.Dispose();
        Jingles.Dispose();
        foreach (var channel in _microphones.Keys.ToList())
        {
            RemoveMicrophone(channel);
        }
    }
}
