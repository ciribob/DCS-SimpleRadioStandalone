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
    public static SoundProblem From(Exception error, bool disconnected)
    {
        var device = error as SoundDeviceException;
        var (title, heading, name) = device?.Kind switch
        {
            SoundDeviceKind.Microphone => ("Audio Input Error", "Problem initialising Audio Input!", "Microphone"),
            SoundDeviceKind.OwnVoiceOutput => ("Audio Output Error", "Problem Initialising Mic Audio Output!", "Mic output"),
            SoundDeviceKind.Speakers => ("Audio Output Error", "Problem Initialising Audio Output!", "Speakers"),
            _ => ("Audio Error", "Problem initialising Audio!", null)
        };
        var text = (disconnected ? "SRS has disconnected from the server.\n\n" : "") +
                   (name == null ? "" : $"{name}: {device!.Device}\n") +
                   $"{Reason(device?.InnerException ?? error)}\n\n" +
                   $"Choose another device{(disconnected ? " and connect again" : "")}. If the problem persists, please post your client log to the " +
                   "support Discord server.";
        return new SoundProblem(title, heading, text, device?.Kind == SoundDeviceKind.Microphone);
    }

    private static string Reason(Exception error)
    {
        return (uint)error.HResult switch
        {
            0x80070005 => "Windows doesn't let SRS use it. Make sure to allow apps to access your microphone in the privacy settings.",
            0x80070490 or 0x88890004 => "It isn't connected any more.",
            0x88890008 => "It doesn't support the sound format that SRS needs.",
            0x8889000A => "Another program is using it, and doesn't share it.",
            0x88890010 => "The audio service of Windows isn't running.",
            _ => $"{error.Message} (0x{error.HResult:X8})"
        };
    }
}
