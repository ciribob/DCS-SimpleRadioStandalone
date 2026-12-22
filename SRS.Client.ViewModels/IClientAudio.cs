using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>The microphone, speakers and sounds of this computer.</summary>
public interface IClientAudio
{
    bool IsMicrophoneAvailable { get; }
    bool IsPreviewing { get; }

    /// <summary>In dB. -100 while there is nothing.</summary>
    float MicrophoneLevel { get; }

    float SpeakerLevel { get; }

    /// <summary>What the volume is multiplied with.</summary>
    float SpeakerBoost { set; }

    /// <summary>Connects the devices to the voice of a connection.</summary>
    void Start(VoiceClient voice);

    void Stop();

    /// <summary>Lets users hear their own microphone.</summary>
    void StartPreview();

    void StopPreview();
    void PlayConnected();
    void PlayDisconnected();
}