using System.Collections.Generic;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Audio;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Properties;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;

/// <summary>The speakers to choose from, and the player's choice for what they hear and for their own voice.</summary>
public class AudioOutputSingleton
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ClientSettingsStore _settings = ClientSettingsStore.Instance;

    private AudioOutputSingleton()
    {
        var devices = AudioDevices.Backend.Outputs();

        var saved = _settings.Current.AudioOutputDeviceId;
        Logger.Info("Audio Output - Saved ID " + saved);
        OutputAudioDevices = Choices(Resources.DefaultSpeakers, devices);
        SelectedAudioOutput = OutputAudioDevices.Find(item => item.Id == saved) ?? OutputAudioDevices[0];

        var savedMic = _settings.Current.MicOutputDeviceId;
        Logger.Info("Mic Audio Output - Saved ID " + savedMic);
        MicOutputAudioDevices = Choices(Resources.DefaultNoPassthru, devices);
        SelectedMicAudioOutput = MicOutputAudioDevices.Find(item => item.Id == savedMic) ?? MicOutputAudioDevices[0];
    }

    public static AudioOutputSingleton Instance { get; } = new();

    public List<AudioDeviceListItem> OutputAudioDevices { get; }

    public AudioDeviceListItem SelectedAudioOutput
    {
        get;
        set
        {
            field = value;
            _settings.Update(s => s with { AudioOutputDeviceId = value?.Id ?? "default" });
        }
    }

    public List<AudioDeviceListItem> MicOutputAudioDevices { get; }

    public AudioDeviceListItem SelectedMicAudioOutput
    {
        get;
        set
        {
            field = value;
            _settings.Update(s => s with { MicOutputDeviceId = value?.Id ?? "" });
        }
    }

    private static List<AudioDeviceListItem> Choices(string none, IEnumerable<AudioDevice> devices)
    {
        return
        [
            new AudioDeviceListItem { Text = none },
            .. devices.Select(device => new AudioDeviceListItem { Text = device.Name, Id = device.Id })
        ];
    }
}