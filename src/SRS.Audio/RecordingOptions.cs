using System.Collections.Generic;

namespace SRS.Audio;

/// <summary>Whether and how transmissions are recorded. Never changes in place.</summary>
public sealed record RecordingOptions
{
    /// <summary>What this computer can write.</summary>
    public static IReadOnlyList<string> Formats { get; } =
        ["opus", .. Recording.AudioRecordingSoundFileWriter.SupportedFormats()];

    public bool RecordAudio { get; init; }
    public bool SingleFileMixdown { get; init; }

    public string RecordingFormat { get; init; } = "mp3";

    /// <summary>A tone in place of players who don't want to be recorded.</summary>
    public bool DisallowedAudioTone { get; init; }
}
