using System;
using System.Collections.Generic;
using System.Linq;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Settings;

namespace SRS.Radios.State;

/// <summary>One player: their radios, side and position, and which programs supply them. Knows no user interface.</summary>
public sealed class PlayerState
{
    private readonly Func<ServerSettings> _server;

    /// <param name="server">The settings of the server the player is connected to.</param>
    public PlayerState(Func<ServerSettings> server)
    {
        _server = server;
    }

    public PlayerRadios Radios { get; } = new();
    public PlayerSideInfo Side { get; } = new();
    public RadioSendingState Sending { get; set; } = new();
    public RadioReceivingState[] Receiving { get; } = new RadioReceivingState[Constants.MAX_RADIOS];

    /// <summary>Which intercom a player without an aircraft is on.</summary>
    public int IntercomOffset { get; set; }

    public bool IsConnected { get; set; }

    /// <summary>The game that supplies the radios.</summary>
    public ProgramLink RadioSource { get; } = new(TimeSpan.FromSeconds(10));

    /// <summary>What says who the player is, also without an aircraft, if the game has that separately.</summary>
    public ProgramLink IdentitySource { get; } = new(TimeSpan.FromSeconds(10));

    /// <summary>A controller's program that says where they are, for a player without an aircraft.</summary>
    public ProgramLink PositionSource { get; } = new(TimeSpan.FromSeconds(5));

    public bool IsGameConnected =>
        RadioSource.IsConnected && (IdentitySource.IsConnected || !IdentitySource.IsExpected);

    /// <summary>The player wants External AWACS mode.</summary>
    public bool ExternalAWACSSelected { get; set; }

    /// <summary>The player is in External AWACS mode.</summary>
    public bool ExternalAWACSConnected =>
        IsConnected && _server().ExternalAWACSMode && ExternalAWACSSelected && !RadioSource.IsConnected;

    /// <summary>When the radios were last sent to the server; 0 to have them sent with the next update.</summary>
    public long LastSent { get; set; }

    public void SendSoon()
    {
        LastSent = 0;
    }

    /// <summary>The position comes from <see cref="PositionSource" />, not from the game.</summary>
    public bool UsesPositionSource => PositionSource.IsConnected && !(RadioSource.IsConnected && Radios.inAircraft);

    public void UpdatePosition(LatLngPosition position)
    {
        Side.LngLngPosition = position;
        Radios.latLng = position;
    }

    public void ClearPositionIfExpired()
    {
        if (!PositionSource.IsConnected && !RadioSource.IsConnected) Side.LngLngPosition = new LatLngPosition();
    }

    /// <summary>How many of the other clients would hear this player on a frequency.</summary>
    public int CountListeners(double frequency, Modulation modulation, IEnumerable<ClientData> others,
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
