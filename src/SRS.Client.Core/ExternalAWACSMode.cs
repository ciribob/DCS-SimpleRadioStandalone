using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios;
using SRS.Radios.State;

namespace SRS.Client.Core;

/// <summary>Radios for a player without a game. The server allows it for the password of a side.</summary>
public sealed class ExternalAWACSMode
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(200);
    private readonly object _lock = new();
    private readonly ClientSession _session;
    private readonly object _intercomLock = new();

    /// <summary>The radios that are the intercom of an aircraft now, as they were before.</summary>
    private readonly Dictionary<int, Radio> _before = [];

    private Task _loop = Task.CompletedTask;
    private Radio[] _radios = [];
    private CancellationTokenSource? _stop;

    internal ExternalAWACSMode(ClientSession session)
    {
        _session = session;
        session.Server.Updated += () =>
        {
            if (!session.Server.Current.InstructorModeAllowed) LeaveIntercoms();
        };
    }

    /// <summary>It was on, and is not any more. Also when the connection ends.</summary>
    public event Action? Stopped;

    /// <summary>To tell the server that it ends, while there is a connection.</summary>
    internal event Func<Task>? Ending;

    /// <summary>The server has accepted the password of this side.</summary>
    public void Start(int coalition)
    {
        lock (_lock)
        {
            _stop?.Cancel();
            var stop = _stop = new CancellationTokenSource();

            _radios = ExternalAWACSRadios.Load(_session.Settings.Current.LastPresetsFolder,
                _session.Settings.Profiles.Current.AllowServerEAMRadioPreset ? _session.Server.CustomEAMRadios : null);

            var player = _session.Player;
            player.ExternalAWACSSelected = true;
            player.SendSoon();
            player.Change(radios => radios.LastUpdate = MonotonicClock.Ticks);

            // one at a time: an earlier connection clears its radios before this one sets them
            var previous = _loop;
            _loop = Task.Run(() => RunAsync(previous, coalition, stop));
        }
    }

    public void Stop()
    {
        bool wasOn;
        lock (_lock)
        {
            _session.Player.ExternalAWACSSelected = false;
            wasOn = _stop is { IsCancellationRequested: false };
            _stop?.Cancel();
        }

        if (!wasOn) return;

        // the radios are gone, so there is nothing to give back
        lock (_intercomLock)
        {
            _before.Clear();
        }

        Stopped?.Invoke();
    }

    /// <summary>
    ///     Instructor mode: turns a radio into the intercom of an aircraft, to listen and talk, until
    ///     <see cref="LeaveIntercom" />. It ends by itself when the server no longer allows it.
    /// </summary>
    public void JoinIntercom(int radioId, uint unitId)
    {
        lock (_intercomLock)
        {
            var radio = _session.Player.Copy().radios[radioId];
            _before.TryAdd(radioId, radio.DeepClone());

            radio.IntercomUnitId = unitId;
            radio.rtMode = Radio.RetransmitMode.DISABLED;
            radio.modulation = Modulation.INTERCOM;
            radio.freqMode = Radio.FreqMode.COCKPIT;
            radio.guardFreqMode = Radio.FreqMode.COCKPIT;
            radio.secFreq = -1;
            radio.volMode = Radio.VolumeMode.OVERLAY;
            radio.freq = 10000;
            radio.freqMin = 1000;
            radio.freqMax = 100000;
            radio.channel = -1;
            radio.model = "INTERCOM";
            radio.name = "INTERCOM";
            radio.encMode = Radio.EncryptionMode.NO_ENCRYPTION;
            radio.rxOnly = false;
            ReplaceRadio(radioId, radio);
        }
    }

    /// <summary>Gives the radio back, if it is an intercom.</summary>
    public void LeaveIntercom(int radioId)
    {
        lock (_intercomLock)
        {
            if (!_before.Remove(radioId, out var before)) return;

            _session.Player.Change(radios => radios.radios[radioId] = before.DeepClone());
            ReplaceRadio(radioId, before);
        }
    }

    private void LeaveIntercoms()
    {
        lock (_intercomLock)
        {
            foreach (var radioId in _before.Keys.ToList()) LeaveIntercom(radioId);
        }
    }

    private void ReplaceRadio(int radio, Radio with)
    {
        if (_radios == null || _radios.Length <= radio) return;

        _radios[radio] = with.DeepClone();
        _session.Player.SendSoon();
    }

    private async Task RunAsync(Task previous, int coalition, CancellationTokenSource source)
    {
        var stop = source.Token;
        await previous;
        Logger.Debug("Starting External AWACS mode");

        var player = _session.Player;
        player.IntercomOffset = 1;
        while (!stop.IsCancellationRequested)
        {
            player.Side.side = coalition;

            // started first: at most this long between updates
            var delay = Task.Delay(Interval, stop);
            await UpdateAsync(new PlayerRadios
            {
                LastUpdate = 0,
                control = PlayerRadios.RadioSwitchControls.HOTAS,
                name = _session.Name,
                ptt = false,
                radios = _radios,
                selected = 1,
                latLng = new LatLngPosition { lat = 0, lng = 0, alt = 0 },
                simultaneousTransmission = false,
                simultaneousTransmissionControl =
                    PlayerRadios.SimultaneousTransmissionControl.ENABLED_INTERNAL_SRS_CONTROLS,
                unit = "EAM",
                //TODO set this to the same for intercom
                unitId = (uint)(PlayerRadios.UnitIdOffset + player.IntercomOffset),
                inAircraft = false
            });

            await delay.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        // not when it only starts again, perhaps for another side
        if (source == _stop)
        {
            player.Side.side = 0;
            await TellServerAsync();
        }

        // after that: the server forgets the name, and this tells it again
        player.SendSoon();
        var none = new PlayerRadios();
        none.Reset();
        await UpdateAsync(none);
        player.IntercomOffset = 1;

        Logger.Debug("Stopped External AWACS mode");
    }

    private async Task TellServerAsync()
    {
        try
        {
            if (Ending != null) await Ending();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Could not tell the server that External AWACS mode ends");
        }
    }

    private async Task UpdateAsync(PlayerRadios message)
    {
        try
        {
            await _session.UpdateRadiosAsync(message);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Could not update the External AWACS radios");
        }
    }
}
