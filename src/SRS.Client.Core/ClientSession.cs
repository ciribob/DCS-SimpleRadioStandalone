using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SRS.Audio;
using SRS.Client.Net;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios;
using SRS.Radios.Presets;
using SRS.Radios.State;
using SRS.Settings;

namespace SRS.Client.Core;

/// <summary>
///     One client: the player and their radios, what can be done to them, and the server they are on. A program can have
///     several. Windows, games and the connection to the server all work on this and don't know each other.
/// </summary>
public sealed class ClientSession
{
    private const string DefaultName = "SRS Client";
    private static readonly long ServerUpdateInterval = TimeSpan.FromSeconds(60).Ticks;
    private static readonly long InhibitDuration = TimeSpan.FromSeconds(5).Ticks;

    private readonly RadioUpdater _updater;
    private long _transmitInhibitedUntil;

    /// <param name="sounds">To share them with another session.</param>
    public ClientSession(ClientSettingsStore settings, RadioSounds? sounds = null)
    {
        Voice = new VoiceSender(Guid);
        Settings = settings;
        Sounds = sounds ?? new RadioSounds();
        Player = new PlayerState(() => Server.Current) { ExternalAWACSSelected = false };

        var files = new FilePresetChannelsStore(settings);
        Presets = Enumerable.Range(1, Constants.MAX_RADIOS - 1) // not the intercom
            .Select(radio => new RadioPresets(Player, radio, settings.Profiles, files, Server.GetPresetChannels)).ToList();
        Controls = new RadioControls(Player, settings.Profiles, Presets);
        Transponder = new TransponderControls(Player);

        _updater = new RadioUpdater(Player, Controls, Presets, settings.Profiles, () => Server.Current)
            { NewAircraft = OnNewAircraftAsync };
        ExternalAWACS = new ExternalAWACSMode(this);
    }

    /// <summary>What identifies this client on a server, as it is sent.</summary>
    public string Guid { get; } = ShortGuid.NewGuid();

    /// <summary>The same as a <see cref="System.Guid" />.</summary>
    public Guid Id => ShortGuid.Decode(Guid);

    /// <summary>
    ///     Numbers the player's voice over all connections. Starting at 1 again, those who still wait for the next packet of
    ///     the last connection would drop the voice as too late.
    /// </summary>
    internal VoiceSender Voice { get; }

    public ClientSettingsStore Settings { get; }
    public RadioSounds Sounds { get; }
    public SyncedServerSettings Server { get; } = new();

    /// <summary>Everyone else on the server.</summary>
    public ConnectedClients Clients { get; } = new();

    public PlayerState Player { get; }
    public RadioControls Controls { get; }
    public TransponderControls Transponder { get; }
    /// <summary>One for each radio, starting with radio 1.</summary>
    public IReadOnlyList<RadioPresets> Presets { get; }
    public ExternalAWACSMode ExternalAWACS { get; }

    public string Name
    {
        get => string.IsNullOrEmpty(Settings.Current.LastSeenName) ? DefaultName : Settings.Current.LastSeenName;
        set => Settings.Update(s => s with { LastSeenName = value });
    }

    /// <summary>Another program, such as VAICOM, needs the microphone for itself.</summary>
    public bool TransmitInhibited => MonotonicClock.Ticks < _transmitInhibitedUntil;

    /// <summary>
    ///     The player has a different aircraft or seat. Its profile is already selected, if the user wants that done for them.
    ///     Raised before its radios are set up, so that another one selected here still applies to them.
    /// </summary>
    public event Func<PlayerRadios, Task>? NewAircraft;

    /// <summary>A game or External AWACS mode has updated the radios, whether or not anything changed.</summary>
    public event Func<Task>? RadiosUpdated;

    /// <summary>Something the server should know. The second argument says whether it includes the radios.</summary>
    public event Func<ClientData, bool, Task>? PlayerChanged;

    /// <summary>What flight panels and LotATC are sent, for others who want it too. Handlers must not wait.</summary>
    public event Action<byte[]>? SentToPrograms;

    /// <summary>Takes over what a game reports, and tells the server if anything changed.</summary>
    public async Task UpdateRadiosAsync(PlayerRadios message)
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

    /// <summary>Stops transmissions for 5 seconds, or allows them again.</summary>
    public void InhibitTransmit(bool inhibit)
    {
        _transmitInhibitedUntil = inhibit ? MonotonicClock.Ticks + InhibitDuration : 0;
    }

    /// <summary>How many others would hear the player on a frequency.</summary>
    public int CountListeners(double frequency, Modulation modulation)
    {
        return Player.CountListeners(frequency, modulation,
            Clients.Clients.Where(client => client.Key != Id).Select(client => client.Value),
            Server.GlobalFrequencies);
    }

    /// <summary>Clears the radios when nothing has updated them for a while.</summary>
    /// <returns>Whether it did.</returns>
    public bool ResetIfStale()
    {
        if (!Player.ResetIfStale()) return false;

        Player.SendSoon();
        return true;
    }

    private Task OnNewAircraftAsync(PlayerRadios aircraft)
    {
        if (Settings.Current.AutoSelectProfile)
            Settings.Profiles.Select(Settings.Profiles.NameFor(aircraft.unit, aircraft.seat));
        return RaiseAsync(NewAircraft, handler => handler(aircraft));
    }

    private Task SendAsync(bool radios)
    {
        // a copy: the connection keeps it, and the player's side and position go on changing
        var client = new ClientData
        {
            RadioInfo = radios ? Player.Radios.ToData() : null,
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

    private static async Task RaiseAsync<T>(T? handlers, Func<T, Task> call) where T : Delegate
    {
        if (handlers == null) return;
        foreach (var handler in handlers.GetInvocationList()) await call((T)handler);
    }
}