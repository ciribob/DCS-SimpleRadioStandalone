using System.Collections.Generic;

namespace SRS.Audio;

/// <summary>Whether and how transmissions are recorded. Never changes in place.</summary>
public sealed record RecordingOptions
{
    public static IReadOnlyList<string> Formats { get; } = ["mp3", "opus"];

    public bool RecordAudio { get; init; }
    public bool SingleFileMixdown { get; init; }

    /// <summary>For MP3: the name of a LAME preset.</summary>
    public string RecordingQuality { get; init; } = "V3";

    public string RecordingFormat { get; init; } = "mp3";

    /// <summary>A tone in place of players who don't want to be recorded.</summary>
    public bool DisallowedAudioTone { get; init; }
}
