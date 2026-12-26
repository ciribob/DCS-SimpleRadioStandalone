using System;

namespace SRS.Audio.Receiving;

/// <summary>What one speaker adds to the sound of a radio.</summary>
internal class TransmissionSegment
{
    public TransmissionSegment(DeJitteredTransmission transmission)
    {
        Audio = transmission.PCMMonoAudio.AsSpan(0, transmission.PCMAudioLength).ToArray();
        Packet = transmission.Packet;
    }

    public float[] Audio { get; }
    public ClientAudio Packet { get; }
}
