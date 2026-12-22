using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

/// <summary>
///     Radios a program has thought up itself, for one without a game. Tune them with the <see cref="ClientSession.Controls" />
///     of the session. Unlike External AWACS mode, it needs no password.
/// </summary>
public sealed class OwnRadios : IGameAdapter
{
    // radios count as gone after 10 seconds
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly Radio[] _radios = new Radio[Constants.MAX_RADIOS];
    private readonly ClientSession _session;
    private readonly CancellationTokenSource _stop = new();

    /// <param name="radios">Starting with radio 1. More than 10 don't fit.</param>
    public OwnRadios(ClientSession session, params IReadOnlyList<Radio> radios)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(radios.Count, _radios.Length - 1);
        _session = session;
        _radios[0] = new Radio();
        for (var i = 1; i < _radios.Length; i++) _radios[i] = i <= radios.Count ? radios[i - 1] : new Radio();
    }

    /// <summary>0 is a spectator, 1 is red and 2 is blue.</summary>
    public int Coalition { get; init; }

    /// <summary>Servers with line of sight or distance limits need to know it.</summary>
    public LatLngPosition Position { get; init; } = new();

    /// <summary>What others see as the aircraft.</summary>
    public string Unit { get; init; } = "SRS";

    public uint UnitId { get; init; } = PlayerRadioInfo.UnitIdOffset + 1;

    public void Start()
    {
        Task.Run(RunAsync);
    }

    public void Dispose()
    {
        _stop.Cancel();
    }

    /// <summary>A radio that can be tuned to anything from 1 to 1000 MHz.</summary>
    /// <param name="frequency">In Hz.</param>
    public static Radio Tunable(double frequency, Modulation modulation = Modulation.AM, string name = "Radio")
    {
        return new Radio
        {
            name = name, freq = frequency, freqMin = 1e6, freqMax = 1e9, modulation = modulation, secFreq = 0,
            freqMode = Radio.FreqMode.OVERLAY, volMode = Radio.VolumeMode.OVERLAY,
            guardFreqMode = Radio.FreqMode.OVERLAY
        };
    }

    private async Task RunAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                // the server's password for External AWACS mode goes before this
                if (!_session.Player.ExternalAwacsSelected) await UpdateAsync();
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Could not update the radios");
            }

            await Task.Delay(Interval, _stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private Task UpdateAsync()
    {
        _session.Player.Side.side = Coalition;
        return _session.UpdateRadiosAsync(new PlayerRadioInfo
        {
            name = _session.Name,
            unit = Unit,
            unitId = UnitId,
            radios = _radios,
            selected = 1,
            latLng = Position,
            control = PlayerRadioInfo.RadioSwitchControls.HOTAS,
            simultaneousTransmissionControl =
                PlayerRadioInfo.SimultaneousTransmissionControl.ENABLED_INTERNAL_SRS_CONTROLS
        });
    }
}