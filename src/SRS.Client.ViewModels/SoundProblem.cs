using System;

namespace SRS.Client.ViewModels;

public enum SoundDeviceKind
{
    Speakers,
    OwnVoiceOutput,
    Microphone
}

/// <summary>A sound device can't be used.</summary>
/// <param name="device">Its name, as the user knows it.</param>
public sealed class SoundDeviceException(SoundDeviceKind kind, string device, Exception cause)
    : Exception($"{kind}: {device}: {cause.Message}", cause)
{
    public SoundDeviceKind Kind { get; } = kind;
    public string Device { get; } = device;
}

/// <summary>What to tell the user when a sound device can't be used.</summary>
/// <param name="IsMicrophone">Then the privacy settings may help.</param>
public sealed record SoundProblem(string Title, string Heading, string Text, bool IsMicrophone)
{
    /// <param name="disconnected">Whether the connection was ended because of it.</param>
    public static SoundProblem From(Exception error, bool disconnected, ClientWords words)
    {
        var device = error as SoundDeviceException;
        var (title, heading, name) = device?.Kind switch
        {
            SoundDeviceKind.Microphone => (words.InputError, words.InputProblem, words.Microphone),
            SoundDeviceKind.OwnVoiceOutput => (words.OutputError, words.OwnVoiceProblem, words.MicOutput),
            SoundDeviceKind.Speakers => (words.OutputError, words.OutputProblem, words.Speakers),
            _ => (words.AudioError, words.AudioProblem, null)
        };
        var text = (disconnected ? words.HasDisconnected + "\n\n" : "") +
                   (name == null ? "" : $"{name}: {device!.Device}\n") +
                   $"{Reason(device?.InnerException ?? error, words)}\n\n" +
                   $"{(disconnected ? words.ChooseAnotherDeviceAndConnect : words.ChooseAnotherDevice)} {words.PostYourLog}";
        return new SoundProblem(title, heading, text, device?.Kind == SoundDeviceKind.Microphone);
    }

    private static string Reason(Exception error, ClientWords words)
    {
        return (uint)error.HResult switch
        {
            0x80070005 => words.DeviceNotAllowed,
            0x80070490 or 0x88890004 => words.DeviceGone,
            0x88890008 => words.DeviceFormat,
            0x8889000A => words.DeviceInUse,
            0x88890010 => words.NoAudioService,
            _ => $"{error.Message} (0x{error.HResult:X8})"
        };
    }
}
