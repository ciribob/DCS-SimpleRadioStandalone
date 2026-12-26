namespace SRS.Audio;

/// <summary>How received voices are cleaned up. Never changes in place.</summary>
internal sealed record ReceivedVoiceOptions
{
    public bool IncomingAudioAGC { get; init; } = true;
    public int IncomingAudioAGCTarget { get; init; } = 14000;
    public int IncomingAudioAGCDecrement { get; init; } = -60;
    public int IncomingAudioAGCLevelMax { get; init; } = 40;
    public bool IncomingAudioDenoise { get; init; } = true;
    public int IncomingAudioDenoiseAttenuation { get; init; } = -30;
}
