namespace SRS.Audio.Receiving;

/// <summary>A packet that waits for its turn, decoded.</summary>
internal class JitterBufferAudio
{
    public float[] Audio { get; internal init; }
    public ulong PacketNumber { get; internal init; }
    public ClientAudio Packet { get; internal init; }
}
