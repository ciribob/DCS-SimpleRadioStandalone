namespace SRS.Audio;

/// <summary>How loud received voices are made. Never changes in place.</summary>
internal sealed record ReceivedVoiceOptions
{
    public bool IncomingAudioAGC { get; init; } = true;

    /// <summary>In dBFS, from -60 to 0. The noise of the radio is relative to it too.</summary>
    public int IncomingAudioAGCTarget { get; init; } = -8;

    /// <summary>The most a quiet voice is raised, in dB.</summary>
    public int IncomingAudioAGCLevelMax { get; init; } = 40;
}
