using System.Diagnostics.CodeAnalysis;
using System;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace SRS.Server.Core;

/// <summary>
///     How much of what a client says about itself the server takes. It keeps that and sends it to everybody, so the
///     client can't decide how big it is.
/// </summary>
internal static class ClientLimits
{
    /// <summary>One message. A client describes one person with up to 11 radios in it, which takes a few KB.</summary>
    public const int MessageBytes = 64 * 1024;

    /// <summary>What may wait to be sent to one client. The list of all clients takes about 2 KB for each of them.</summary>
    public const long WaitingBytes = 10 * 1024 * 1024;

    /// <summary>What may wait for all clients together. Beyond it, those with the most waiting are disconnected.</summary>
    public const long WaitingBytesForAll = 128 * 1024 * 1024;

    /// <summary>Connections from one address that haven't joined yet. Clients join as soon as they are connected.</summary>
    public const int NotJoined = 50;

    /// <summary>Wrong External AWACS passwords from one address in a minute.</summary>
    public const int WrongPasswords = 10;

    /// <summary>
    ///     How often somebody gets the list of all clients, and everybody the settings, at once and in a second. These
    ///     answers are long and the question is short; clients ask once.
    /// </summary>
    public const int AnswerBurst = 100, AnswersPerSecond = 5;

    /// <summary>A voice packet. The longest that Opus makes for 40 ms has less than 3000.</summary>
    public const int VoiceBytes = 4096;

    /// <summary>Frequencies in one voice packet. A client has 11 radios, but External Audio can be given more.</summary>
    public const int VoiceFrequencies = 100;

    /// <summary>
    ///     Voice packets a client can send at once, and in a second. A client that keeps talking sends 25 a second, and one that
    ///     relays others 25 for each of them.
    /// </summary>
    public const int VoiceBurst = 1000, VoicePerSecond = 500;

    /// <summary>The people one gateway speaks for.</summary>
    public const int GatewayClients = 2000;

    /// <summary>SRS makes GUIDs of 22 characters.</summary>
    private const int GuidLength = 64;

    /// <summary>Names of players, aircraft and cockpit sounds. The client's own box for a name stops at 32.</summary>
    private const int TextLength = 128;

    public static bool HasUsableGuid([NotNullWhen(true)] ClientData? client)
    {
        return !string.IsNullOrEmpty(client?.ClientGuid) && client.ClientGuid.Length <= GuidLength;
    }

    /// <summary>
    ///     Cuts what is too long and fills in what is missing. Fewer radios than usual stay as they are; one that is
    ///     missing in between becomes a disabled one, so that those after it keep their place.
    /// </summary>
    public static void Apply(ClientData client)
    {
        client.Name = Cut(client.Name);
        if (client.RadioInfo is not { } info) return;

        info.unit = Cut(info.unit);
        if (info.ambient != null) info.ambient.abType = Cut(info.ambient.abType);

        info.radios ??= new PlayerRadioData().radios;
        if (info.radios.Length > Constants.MAX_RADIOS) Array.Resize(ref info.radios, Constants.MAX_RADIOS);
        for (var i = 0; i < info.radios.Length; i++) info.radios[i] ??= new RadioData();
    }

    private static string Cut(string? text)
    {
        if (text == null) return "";
        if (text.Length <= TextLength) return text;

        // an emoji takes two characters: never leave half of one
        return text[..(char.IsHighSurrogate(text[TextLength - 1]) ? TextLength - 1 : TextLength)];
    }
}
