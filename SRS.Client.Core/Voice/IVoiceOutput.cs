using SRS.Audio.Models;
using SRS.Protocol.Player;

namespace SRS.Client.Core.Voice;

/// <summary>Where voice and the tones of the player's own transmissions go. Normally the <see cref="VoiceMixer" />.</summary>
public interface IVoiceOutput
{
    /// <summary>A packet to play on one radio.</summary>
    void Play(ClientAudio audio);

    void TransmissionStarted(int radio, bool encrypted, float volume, Modulation modulation);
    void TransmissionEnded(int radio, float volume, Modulation modulation);
}