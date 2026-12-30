namespace SRS.Audio;

/// <summary>How loud received voices are made. Never changes in place.</summary>
internal sealed record ReceivedVoiceOptions
{
    public bool IncomingAudioAGC { get; init; } = true;

    /// <summary>In dBFS, from -60 to 0. The noise of the radio is relative to it too.</summary>
    public int IncomingAudioAGCTarget { get; init; } = -8;

    /// <summary>The most a quiet voice is raised, in dB.</summary>
    public int IncomingAudioAGCLevelMax { get; init; } = 40;

    /// <summary>In ms, from 1 to 200: how fast a loud voice is lowered.</summary>
    public int IncomingAudioAGCAttack { get; init; } = 20;

    /// <summary>In ms, from 10 to 500: how fast a quiet one is raised.</summary>
    public int IncomingAudioAGCRelease { get; init; } = 80;
}
