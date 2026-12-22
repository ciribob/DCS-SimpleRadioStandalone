using System.Collections.Generic;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Audio;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Properties;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;

/// <summary>The microphones to choose from, and the player's choice.</summary>
public class AudioInputSingleton
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ClientSettingsStore _settings = ClientSettingsStore.Instance;

    private AudioInputSingleton()
    {
        var saved = _settings.Current.AudioInputDeviceId;
        Logger.Info("Audio Input - Saved ID " + saved);

        var devices = AudioDevices.Backend.Inputs();
        MicrophoneAvailable = devices.Count > 0;
        if (!MicrophoneAvailable)
        {
            Logger.Info("Audio Input - No audio input devices available, disabling mic preview");
            InputAudioDevices = [];
            return;
        }

        InputAudioDevices =
        [
            new AudioDeviceListItem { Text = Resources.DefaultMicrophone },
            .. devices.Select(device => new AudioDeviceListItem { Text = device.Name, Id = device.Id })
        ];
        SelectedAudioInput = InputAudioDevices.Find(item => item.Id != null && item.Id.Trim() == saved.Trim()) ??
                             InputAudioDevices[0];
    }

    public static AudioInputSingleton Instance { get; } = new();

    public List<AudioDeviceListItem> InputAudioDevices { get; }

    public AudioDeviceListItem SelectedAudioInput
    {
        get;
        set
        {
            field = value;
            // the choice stays for when there is a microphone again
            if (MicrophoneAvailable)
                _settings.Update(s => s with { AudioInputDeviceId = value?.Id ?? "default" });
        }
    }

    // Indicates whether a valid microphone is available - deactivating audio input controls and transmissions otherwise
    public bool MicrophoneAvailable { get; }
}