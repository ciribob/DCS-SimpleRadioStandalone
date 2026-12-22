using System;
using System.Collections.Generic;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

/// <summary>One player: their radios, side and position, and which programs supply them. Knows no user interface.</summary>
public sealed class PlayerState
{
    private static readonly long GameTimeout = TimeSpan.FromSeconds(10).Ticks;
    private static readonly long LotATCTimeout = TimeSpan.FromSeconds(5).Ticks;
    private readonly Func<ServerSettings> _server;

    /// <param name="server">The settings of the server the player is connected to.</param>
    public PlayerState(Func<ServerSettings> server)
    {
        _server = server;
    }

    public DCSPlayerRadioInfo Radios { get; } = new();
    public DCSPlayerSideInfo Side { get; } = new();
    public RadioSendingState Sending { get; set; } = new();
    public RadioReceivingState[] Receiving { get; } = new RadioReceivingState[Constants.MAX_RADIOS];

    /// <summary>Which intercom a player without an aircraft is on.</summary>
    public int IntercomOffset { get; set; }

    public bool IsConnected { get; set; }

    // MonotonicClock ticks of the last message from each program
    public long GameGuiLastReceived { get; set; }
    public long GameExportLastReceived { get; set; }
    public long LotATCLastReceived { get; set; }

    public bool IsLotATCConnected => LotATCLastReceived >= MonotonicClock.Ticks - LotATCTimeout;
    public bool IsGameGuiConnected => GameGuiLastReceived >= MonotonicClock.Ticks - GameTimeout;
    public bool IsGameExportConnected => GameExportLastReceived >= MonotonicClock.Ticks - GameTimeout;
    public bool IsGameConnected => IsGameGuiConnected && IsGameExportConnected;

    /// <summary>The player wants External AWACS mode.</summary>
    public bool ExternalAwacsSelected { get; set; }

    /// <summary>The player is in External AWACS mode.</summary>
    public bool ExternalAwacsConnected =>
        IsConnected && _server().ExternalAwacsMode && ExternalAwacsSelected && !IsGameExportConnected;

    /// <summary>When the radios were last sent to the server; 0 to have them sent with the next update.</summary>
    public long LastSent { get; set; }

    public void SendSoon()
    {
        LastSent = 0;
    }

    public bool ShouldUseLotATCPosition()
    {
        return IsLotATCConnected && !(IsGameExportConnected && Radios.inAircraft);
    }

    public void UpdatePosition(LatLngPosition position)
    {
        Side.LngLngPosition = position;
        Radios.latLng = position;
    }

    public void ClearPositionIfExpired()
    {
        if (!IsLotATCConnected && !IsGameExportConnected) Side.LngLngPosition = new LatLngPosition();
    }

    /// <summary>How many of the other clients would hear this player on a frequency.</summary>
    public int CountListeners(double frequency, Modulation modulation, IEnumerable<SRClientBase> others,
        IReadOnlyCollection<double> globalFrequencies)
    {
        var server = _server();
        if (!server.ShowTunedCount) return 0;

        var everySide = !server.CoalitionAudioSecurity || globalFrequencies.Contains(frequency);
        return others.Count(client => (everySide || client.Coalition == Side.side) &&
                                      client.RadioInfo?.CanHearTransmission(frequency, modulation, 0, false,
                                          Radios.unitId, [], out _, out _) != null);
    }
}