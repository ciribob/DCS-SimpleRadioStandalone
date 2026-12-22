using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>The microphone, speakers and sounds of this computer.</summary>
public interface IClientAudio
{
    /// <summary>The first one stands for the default. Empty when there is no microphone.</summary>
    IReadOnlyList<SoundDevice> Microphones { get; }

    /// <summary>The first one stands for the default.</summary>
    IReadOnlyList<SoundDevice> Speakers { get; }

    /// <summary>Where users can send their own voice, usually for recording. The first one stands for nowhere.</summary>
    IReadOnlyList<SoundDevice> OwnVoiceOutputs { get; }

    bool IsPreviewing { get; }

    /// <summary>In dB. -100 while there is nothing.</summary>
    float MicrophoneLevel { get; }

    float SpeakerLevel { get; }

    /// <summary>What the volume is multiplied with.</summary>
    float SpeakerBoost { set; }

    /// <summary>Connects the devices to the voice of a connection.</summary>
    void Start(VoiceClient voice, ChosenDevices devices);

    void Stop();

    /// <summary>Lets users hear their own microphone.</summary>
    void StartPreview(ChosenDevices devices);

    void StopPreview();
    void PlayConnected();
    void PlayDisconnected();
}