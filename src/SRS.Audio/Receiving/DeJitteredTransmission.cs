namespace SRS.Audio.Receiving;

/// <summary>Sound for one read of the speakers. It can be from several packets.</summary>
internal struct DeJitteredTransmission
{
    /// <summary>The last one it is from.</summary>
    public ClientAudio Packet { get; set; }

    public float[] PCMMonoAudio { get; set; }
    public int PCMAudioLength { get; set; }
}
