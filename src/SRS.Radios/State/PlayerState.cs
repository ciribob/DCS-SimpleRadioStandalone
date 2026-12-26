using System;
using System.Collections.Generic;
using System.Threading;
using System.Linq;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Settings;

namespace SRS.Radios.State;

/// <summary>One player: their radios, side and position, and which programs supply them. Knows no user interface.</summary>
public sealed class PlayerState
{
    private readonly Lock _changing = new();
    private int _changes; // that are inside each other
    private volatile PlayerRadios _published = new();
    private readonly Func<ServerRules> _server;

    /// <param name="server">The settings of the server the player is connected to.</param>
    public PlayerState(Func<ServerRules> server)
    {
        _server = server;
    }

    /// <summary>
    ///     The radios after the last change. Every change makes new ones, so these stay as they are and fit together: look
    ///     several things up in the same ones. To change anything, use <see cref="Change" />.
    /// </summary>
    public PlayerRadios Radios => _published;

    /// <summary>Those that are changed. Only while <see cref="Changing" />.</summary>
    internal PlayerRadios Live { get; } = new();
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

    /// <summary>One change at a time. It must be quick: no waiting, and no events.</summary>
    public void Change(Action<PlayerRadios> change)
    {
        using var _ = Changing();
        change(Live);
    }

    /// <summary>Keeps others from changing the radios. The same thread can take it again. At the end everyone sees the change.</summary>
    internal ChangeScope Changing()
    {
        _changing.Enter();
        _changes++;
        return new ChangeScope(this);
    }

    private void EndChange()
    {
        if (--_changes == 0) _published = Live.DeepClone();
        _changing.Exit();
    }

    /// <summary>The radios, for somebody who wants to change them for a purpose of their own.</summary>
    public PlayerRadios Copy()
    {
        return Radios.DeepClone();
    }

    /// <summary>There is no player any more.</summary>
    public void Reset()
    {
        using var _ = Changing();
        Live.Reset();
        Side.Reset();
    }

    /// <summary>When nothing has updated the radios for a while.</summary>
    /// <returns>Whether there was anything to reset.</returns>
    public bool ResetIfStale()
    {
        if (Radios is var seen && (seen.IsCurrent() || seen.LastUpdate <= 0)) return false; // nearly always

        using var _ = Changing();
        if (Live.IsCurrent() || Live.LastUpdate <= 0) return false;

        Reset();
        return true;
    }

    public void SendSoon()
    {
        LastSent = 0;
    }

    /// <summary>The position comes from <see cref="PositionSource" />, not from the game.</summary>
    public bool UsesPositionSource => PositionSource.IsConnected && !(RadioSource.IsConnected && Radios.inAircraft);

    public void UpdatePosition(LatLngPosition position)
    {
        using var _ = Changing();
        Side.LngLngPosition = position;
        Live.latLng = position;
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

    internal readonly ref struct ChangeScope(PlayerState player)
    {
        public void Dispose()
        {
            player.EndChange();
        }
    }
}
