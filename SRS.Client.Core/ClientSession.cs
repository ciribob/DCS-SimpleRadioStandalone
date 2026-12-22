using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.RadioChannels;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

/// <summary>
///     One client: the player and their radios, what can be done to them, and the server they are on. A program can have
///     several. Windows, games and the connection to the server all work on this and don't know each other.
/// </summary>
public sealed class ClientSession
{
    private const string DefaultAtcToolName = "LotATC";
    private const string DefaultName = "SRS Client";
    private static readonly long ServerUpdateInterval = TimeSpan.FromSeconds(60).Ticks;
    private static readonly long InhibitDuration = TimeSpan.FromSeconds(5).Ticks;

    private readonly RadioUpdater _updater;
    private string _atcToolName = DefaultAtcToolName;
    private long _transmitInhibitedUntil;

    /// <param name="presets">
    ///     The presets of a radio (1 is the first), for programs that show them. Without it they are only used by the controls.
    /// </param>
    public ClientSession(ClientSettingsStore settings, Func<ClientSession, int, IRadioPresets> presets = null)
    {
        Settings = settings;
        Player = new PlayerState(() => Server.Current) { ExternalAwacsSelected = false };

        var all = new IRadioPresets[Constants.MAX_RADIOS];
        Presets = all;
        Controls = new RadioControls(Player, settings.Profiles, all);
        Transponder = new TransponderControls(Player);
        for (var i = 0; i < all.Length; i++) all[i] = presets?.Invoke(this, i + 1) ?? new RadioPresets(this, i + 1);

        _updater = new RadioUpdater(Player, Controls, all, settings.Profiles, () => Server.Current)
            { NewAircraft = message => RaiseAsync(NewAircraft, handler => handler(message)) };
        ExternalAwacs = new ExternalAwacsMode(this);
    }

    /// <summary>What identifies this client on a server.</summary>
    public string Guid { get; } = ShortGuid.NewGuid();

    public ClientSettingsStore Settings { get; }
    public SyncedServerSettings Server { get; } = new();

    /// <summary>Everyone else on the server.</summary>
    public ConnectedClients Clients { get; } = new();

    public PlayerState Player { get; }
    public RadioControls Controls { get; }
    public TransponderControls Transponder { get; }
    public IReadOnlyList<IRadioPresets> Presets { get; }
    public ExternalAwacsMode ExternalAwacs { get; }

    public string Name
    {
        get => string.IsNullOrEmpty(Settings.Current.LastSeenName) ? DefaultName : Settings.Current.LastSeenName;
        set => Settings.Update(s => s with { LastSeenName = value });
    }

    /// <summary>What the program that speaks LotATC's protocol calls itself.</summary>
    public string AtcToolName => Player.IsLotATCConnected ? _atcToolName : DefaultAtcToolName;

    /// <summary>Another program, such as VAICOM, needs the microphone for itself.</summary>
    public bool TransmitInhibited => MonotonicClock.Ticks < _transmitInhibitedUntil;

    /// <summary>
    ///     The player has a different aircraft or seat. Raised before its radios are set up, so that a profile selected here
    ///     already applies to them.
    /// </summary>
    public event Func<PlayerRadioInfo, Task> NewAircraft;

    /// <summary>A game or External AWACS mode has updated the radios, whether or not anything changed.</summary>
    public event Func<Task> RadiosUpdated;

    /// <summary>Something the server should know. The second argument says whether it includes the radios.</summary>
    public event Func<SRClientBase, bool, Task> PlayerChanged;

    /// <summary>What flight panels and LotATC are sent, for others who want it too. Handlers must not wait.</summary>
    public event Action<byte[]> SentToPrograms;

    /// <summary>Takes over what a game reports, and tells the server if anything changed.</summary>
    public async Task UpdateRadiosAsync(PlayerRadioInfo message)
    {
        var changed = await _updater.UpdateAsync(message);
        await RaiseAsync(RadiosUpdated, handler => handler());

        if (!changed && Player.LastSent >= 1 && MonotonicClock.Ticks - Player.LastSent <= ServerUpdateInterval) return;
        Player.LastSent = MonotonicClock.Ticks;
        await SendAsync(true);
    }

    /// <summary>Tells the server the player's name, side, seat and position. Radios go with <see cref="UpdateRadiosAsync" />.</summary>
    public Task SendPlayerAsync()
    {
        return SendAsync(false);
    }

    /// <summary>Called by adapters with what they send to their program: see <see cref="SentToPrograms" />.</summary>
    public void PassToPrograms(byte[] message)
    {
        SentToPrograms?.Invoke(message);
    }

    /// <summary>A program that speaks LotATC's protocol is there. It may say what it is called.</summary>
    public void AtcToolSeen(string name)
    {
        if (!Player.IsLotATCConnected) _atcToolName = DefaultAtcToolName;
        if (!string.IsNullOrEmpty(name)) _atcToolName = name;
        Player.LotATCLastReceived = MonotonicClock.Ticks;
    }

    /// <summary>Stops transmissions for 5 seconds, or allows them again.</summary>
    public void InhibitTransmit(bool inhibit)
    {
        _transmitInhibitedUntil = inhibit ? MonotonicClock.Ticks + InhibitDuration : 0;
    }

    /// <summary>How many others would hear the player on a frequency.</summary>
    public int CountListeners(double frequency, Modulation modulation)
    {
        return Player.CountListeners(frequency, modulation,
            Clients.Clients.Where(client => client.Key != Guid).Select(client => client.Value),
            Server.GlobalFrequencies);
    }

    /// <summary>Clears the radios when nothing has updated them for a while.</summary>
    /// <returns>Whether it did.</returns>
    public bool ResetIfStale()
    {
        if (Player.Radios.IsCurrent() || Player.Radios.LastUpdate <= 0) return false;

        Player.Side.Reset();
        Player.Radios.Reset();
        Player.SendSoon();
        return true;
    }

    private Task SendAsync(bool radios)
    {
        // a copy: the connection keeps it, and the player goes on changing
        var client = new SRClientBase
        {
            RadioInfo = radios ? Player.Radios.ConvertToRadioBase() : null,
            ClientGuid = Guid,
            Coalition = Player.Side.side,
            LatLngPosition = Player.Side.LngLngPosition,
            Seat = Player.Side.seat,
            Name = Name,
            AllowRecord = Settings.Current.AllowRecording,
            DISEntityId = Settings.Current.DisEntityId
        }.DeepClone();
        return RaiseAsync(PlayerChanged, handler => handler(client, radios));
    }

    private static async Task RaiseAsync<T>(T handlers, Func<T, Task> call) where T : Delegate
    {
        if (handlers == null) return;
        foreach (var handler in handlers.GetInvocationList()) await call((T)handler);
    }
}