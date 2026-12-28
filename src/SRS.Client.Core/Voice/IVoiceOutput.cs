using SRS.Audio.Receiving;

namespace SRS.Client.Core.Voice;

/// <summary>Where received voice goes. Normally the <see cref="VoiceMixer" />.</summary>
internal interface IVoiceOutput
{
    /// <summary>A packet to play on all radios that receive it.</summary>
    void Play(ClientAudio audio);
}