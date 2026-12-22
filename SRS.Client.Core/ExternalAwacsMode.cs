using System;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

/// <summary>Radios for a player without a game. The server allows it for the password of a side.</summary>
public sealed class ExternalAwacsMode
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(200);
    private readonly object _lock = new();
    private readonly ClientSession _session;
    private Task _loop = Task.CompletedTask;
    private Radio[] _radios;
    private CancellationTokenSource _stop;

    internal ExternalAwacsMode(ClientSession session)
    {
        _session = session;
    }

    /// <summary>It was on, and is not any more. Also when the connection ends.</summary>
    public event Action Stopped;

    /// <summary>The server has accepted the password of this side.</summary>
    public void Start(int coalition)
    {
        lock (_lock)
        {
            _stop?.Cancel();
            var stop = _stop = new CancellationTokenSource();

            _radios = ExternalAwacsRadios.Load(_session.Settings.Current.LastPresetsFolder,
                _session.Settings.Profiles.Current.AllowServerEamRadioPreset ? _session.Server.CustomEAMRadios : null);

            var player = _session.Player;
            player.ExternalAwacsSelected = true;
            player.SendSoon();
            player.Radios.LastUpdate = MonotonicClock.Ticks;

            // one at a time: an earlier connection clears its radios before this one sets them
            var previous = _loop;
            _loop = Task.Run(() => RunAsync(previous, coalition, stop.Token));
        }
    }

    public void Stop()
    {
        bool wasOn;
        lock (_lock)
        {
            _session.Player.ExternalAwacsSelected = false;
            wasOn = _stop is { IsCancellationRequested: false };
            _stop?.Cancel();
        }

        if (wasOn) Stopped?.Invoke();
    }

    /// <summary>Instructor mode: puts another radio in place of one from the file.</summary>
    public void ReplaceRadio(int radio, Radio with)
    {
        if (_radios == null || _radios.Length <= radio) return;

        _radios[radio] = with.DeepClone();
        _session.Player.SendSoon();
    }

    private async Task RunAsync(Task previous, int coalition, CancellationToken stop)
    {
        await previous;
        Logger.Debug("Starting External AWACS mode");

        var player = _session.Player;
        player.IntercomOffset = 1;
        while (!stop.IsCancellationRequested)
        {
            player.Side.side = coalition;

            // started first: at most this long between updates
            var delay = Task.Delay(Interval, stop);
            await UpdateAsync(new PlayerRadioInfo
            {
                LastUpdate = 0,
                control = PlayerRadioInfo.RadioSwitchControls.HOTAS,
                name = _session.Name,
                ptt = false,
                radios = _radios,
                selected = 1,
                latLng = new LatLngPosition { lat = 0, lng = 0, alt = 0 },
                simultaneousTransmission = false,
                simultaneousTransmissionControl =
                    PlayerRadioInfo.SimultaneousTransmissionControl.ENABLED_INTERNAL_SRS_CONTROLS,
                unit = "EAM",
                //TODO set this to the same for intercom
                unitId = (uint)(PlayerRadioInfo.UnitIdOffset + player.IntercomOffset),
                inAircraft = false
            });

            await delay.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        var none = new PlayerRadioInfo();
        none.Reset();
        await UpdateAsync(none);
        player.IntercomOffset = 1;

        Logger.Debug("Stopped External AWACS mode");
    }

    private async Task UpdateAsync(PlayerRadioInfo message)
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
