using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net;
using NLog;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Settings;

namespace SRS.Server.Core;

/// <summary>Who hears a voice packet. Knows nothing of sockets.</summary>
internal sealed class VoiceRecipients
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly List<int> NoBlockedRadios = []; // only clients know theirs

    private readonly ConcurrentDictionary<string, ServerClient> _clients;
    private List<double> _lobbyFrequencies = [];
    private List<double> _testFrequencies = [];

    public VoiceRecipients(ConcurrentDictionary<string, ServerClient> clients, ServerSettings settings)
    {
        _clients = clients;
        UseFrequencies(settings);
    }

    public void UseFrequencies(ServerSettings settings)
    {
        _testFrequencies = ServerRules.ParseFrequencies(settings.TestFrequencies);
        _lobbyFrequencies = ServerRules.ParseFrequencies(settings.GlobalLobbyFrequencies);
        Logger.Info($"Test frequencies: {string.Join(", ", _testFrequencies)} Hz, " +
                    $"global frequencies: {string.Join(", ", _lobbyFrequencies)} Hz");
    }

    /// <param name="findAddress">For clients whose voice address isn't known yet. Null if there is none.</param>
    /// <returns>Their addresses. Empty if nobody hears it.</returns>
    public HashSet<IPEndPoint> Of(UDPVoicePacket voice, ServerClient sender, ServerSettings settings,
        Func<ServerClient, IPEndPoint?> findAddress)
    {
        var recipients = new HashSet<IPEndPoint>();
        // not allowed to be relayed any further
        if (voice.RetransmissionCount > settings.RetransmissionNodeLimit) return recipients;

        var lobby = IsOnOneOf(_lobbyFrequencies, voice);
        foreach (var (guid, client) in _clients)
        {
            if (guid == sender.ClientGuid)
            {
                if (client.VoipPort is { } own && IsOnOneOf(_testFrequencies, voice)) recipients.Add(own);
                continue;
            }

            // the gateway itself hears everything for them
            if (client.GatewayClient) continue;
            if ((client.VoipPort ?? findAddress(client)) is not { } address) continue;

            if (lobby || client.Gateway || Hears(client, voice, sender.Coalition, settings)) recipients.Add(address);
        }

        return recipients;
    }

    private static bool Hears(ServerClient client, UDPVoicePacket voice, int coalition, ServerSettings settings)
    {
        if (settings.CoalitionAudioSecurity && client.Coalition != coalition) return false;
        if (client.RadioInfo is not { } radios) return false;

        for (var i = 0; i < voice.Frequencies.Length; i++)
            if (radios.CanHearTransmission(voice.Frequencies[i], (Modulation)voice.Modulations[i], voice.Encryptions[i],
                    settings.StrictRadioEncryption, voice.UnitId, NoBlockedRadios, out _, out _) != null)
                return true;

        return false;
    }

    private static bool IsOnOneOf(List<double> frequencies, UDPVoicePacket voice)
    {
        foreach (var frequency in voice.Frequencies)
        foreach (var other in frequencies)
            if (RadioData.FreqCloseEnough(other, frequency))
                return true;

        return false;
    }
}
