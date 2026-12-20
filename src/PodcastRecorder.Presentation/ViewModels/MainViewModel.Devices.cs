using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PodcastRecorder.App.Localization;
using PodcastRecorder.App.Services;
using PodcastRecorder.Audio.Devices;
using PodcastRecorder.Audio.Masking;

namespace PodcastRecorder.App.ViewModels;

public partial class MainViewModel
{
    public IReadOnlyList<AudioDevice> InputDevices { get; private set; } = [];

    public IReadOnlyList<AudioDevice> OutputDevices { get; private set; } = [];

    public bool HasMicrophones => _microphoneStrips.Count > 0;

    [RelayCommand]
    private void OpenAudioSettings() => SelectedTab = 3;

    /// <summary>The device picked in the "add microphone" box.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddMicrophoneCommand))]
    public partial AudioDevice? InputToAdd { get; set; }

    [ObservableProperty]
    public partial AudioDevice? SelectedOutput { get; set; }

    partial void OnSelectedOutputChanged(AudioDevice? value)
    {
        if (!_initialized) return;
        try
        {
            if (value is null) _engine.StopOutput();
            else _engine.StartOutput(_devices, value.Id);
        }
        catch (Exception ex)
        {
            StatusMessage = Loc.F("Main_OutputOpenFailed", ex.Message);
        }
    }

    [RelayCommand(CanExecute = nameof(CanAddMicrophone))]
    private void AddMicrophone()
    {
        if (InputToAdd is { } device) AddMicrophone(device, new MicrophoneSettings { DeviceId = device.Id });
        InputToAdd = null;
    }

    private void AddMicrophone(AudioDevice device, MicrophoneSettings saved)
    {
        try
        {
            var microphone = _devices.OpenInput(device.Id);
            microphone.Stopped += (_, ex) =>
            {
                if (ex is not null) _ui.Post(_ => StatusMessage = Loc.F("Main_MicStopped", device.Name, ex.Message), null);
            };
            int number = NextMicrophoneNumber();
            var channel = _engine.AddMicrophone(microphone, Loc.F("Main_MicName", number));
            var strip = new ChannelStripViewModel(channel, device.Name, RemoveMicrophone)
            {
                MicrophoneNumber = number,
                NameSource = () => Loc.F("Main_MicName", number),
                DeviceId = device.Id,
                Volume = saved.Volume,
                MonitorEnabled = saved.MonitorEnabled,
                MaskChanged = OnMicrophoneMaskChanged,
            };
            strip.Mask = MaskOption.For(saved.Mask ?? (saved.Masked ? _settings.VoiceMaskStyle : null));
            _microphoneStrips.Add(strip);
            Channels.Insert(_microphoneStrips.Count - 1, strip);
            OnPropertyChanged(nameof(HasMicrophones));
        }
        catch (Exception ex)
        {
            StatusMessage = Loc.F("Main_MicOpenFailed", device.Name, ex.Message);
        }

        AddMicrophoneCommand.NotifyCanExecuteChanged();
    }

    private bool CanAddMicrophone() => IsIdle && InputToAdd is { } device && _microphoneStrips.All(m => m.DeviceId != device.Id);

    private void RemoveMicrophone(ChannelStripViewModel strip)
    {
        if (!IsIdle)
        {
            StatusMessage = Loc.T("Main_CannotRemoveMic");
            return;
        }

        _engine.RemoveMicrophone(strip.Channel);
        _microphoneStrips.Remove(strip);
        Channels.Remove(strip);
        OnPropertyChanged(nameof(HasMicrophones));
        NotifyMaskChanged();
        AddMicrophoneCommand.NotifyCanExecuteChanged();
    }

    private int NextMicrophoneNumber()
    {
        int n = 1;
        while (_microphoneStrips.Any(m => m.MicrophoneNumber == n)) n++;
        return n;
    }

    private void LoadMicrophones()
    {
        var saved = _settings.Microphones;
        if (saved.Count == 0)
        {
            // Settings from the first versions had one microphone; a fresh install uses the default device.
            var id = _settings.InputDeviceId ?? _devices.DefaultInputId;
            if (id is not null) saved = [new MicrophoneSettings { DeviceId = id, Volume = _settings.MicrophoneVolume }];
        }

        foreach (var microphone in saved)
        {
            if (InputDevices.FirstOrDefault(d => d.Id == microphone.DeviceId) is { } device)
            {
                AddMicrophone(device, microphone);
            }
        }
    }

    private static AudioDevice? Pick(IReadOnlyList<AudioDevice> devices, string? savedId, string? defaultId) =>
        devices.FirstOrDefault(d => d.Id == savedId)
        ?? devices.FirstOrDefault(d => d.Id == defaultId)
        ?? devices.FirstOrDefault();
}
