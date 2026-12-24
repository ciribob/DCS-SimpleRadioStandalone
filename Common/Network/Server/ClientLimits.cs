using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;

/// <summary>
///     How much of what a client says about itself the server takes. It keeps that description for as long as the
///     client is connected and sends it to everybody else, so its size cannot be left to the client.
/// </summary>
internal static class ClientLimits
{
    /// <summary>A client's GUID has 22 characters.</summary>
    public const int MaxGuidLength = 64;

    /// <summary>Player, unit and ambient sound names. The client's own name box stops at 32.</summary>
    public const int MaxTextLength = 128;

    /// <summary>A message has to say which client it is about, with a GUID of a plausible size.</summary>
    public static bool HasUsableGuid(SRClientBase client)
    {
        return !string.IsNullOrEmpty(client?.ClientGuid) && client.ClientGuid.Length <= MaxGuidLength;
    }

    /// <summary>Cuts long texts and radios beyond <see cref="Constants.MAX_RADIOS" />; fewer radios stay as they are.</summary>
    public static void Trim(SRClientBase client)
    {
        client.Name = Cut(client.Name);

        var info = client.RadioInfo;
        if (info == null) return;

        info.unit = Cut(info.unit);
        if (info.ambient != null) info.ambient.abType = Cut(info.ambient.abType);
        if (info.radios != null && info.radios.Length > Constants.MAX_RADIOS)
            Array.Resize(ref info.radios, Constants.MAX_RADIOS);
    }

    private static string Cut(string text)
    {
        if (text == null || text.Length <= MaxTextLength) return text;

        // never half a character (an emoji takes two)
        var length = char.IsHighSurrogate(text[MaxTextLength - 1]) ? MaxTextLength - 1 : MaxTextLength;
        return text.Substring(0, length);
    }
}
