using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Client.State;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;

/// <summary>
///     Takes the aircraft's radios from the DCS export script, and reports their state back to the overlay in DCS and to
///     flight panel programs.
/// </summary>
public sealed class DCSExport : IGameAdapter
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private readonly UDPListener _listener;
    private readonly UdpClient _sender = new();
    private readonly ClientSession _session;
    private volatile bool _stopped;

    public DCSExport(ClientSession session)
    {
        _session = session;
        _listener = new UDPListener("the DCS export script", () => session.Settings.Current.DCSIncomingPort,
            ReceiveAsync);
    }

    public void Start()
    {
        _session.RadiosUpdated += ReportAsync;
        _listener.Start();
    }

    public void Dispose()
    {
        _stopped = true;
        _session.RadiosUpdated -= ReportAsync;
        _listener.Dispose();
        _sender.Dispose();
        _session.Player.GameExportLastReceived = -1;
    }

    private async Task ReceiveAsync(string json)
    {
        var message = JsonSerializer.Deserialize<PlayerRadioInfo>(json.Trim(), Json);
        Logger.Debug($"Received from DCS: {json}");

        if (!string.IsNullOrWhiteSpace(message.name) && message.name != "Unknown" && message.name != _session.Name)
            _session.Name = message.name;

        _session.Player.GameExportLastReceived = MonotonicClock.Ticks;

        // External AWACS mode has its own radios
        if (!_session.Player.ExternalAwacsSelected) await _session.UpdateRadiosAsync(message);
    }

    private async Task ReportAsync()
    {
        try
        {
            var player = _session.Player;
            var radios = player.Radios;
            var listeners = new int[11];
            if (player.IsConnected && radios.IsCurrent())
                for (var i = 0; i < listeners.Length; i++)
                    if (radios.radios[i].modulation != Modulation.DISABLED)
                        listeners[i] = _session.CountListeners(radios.radios[i].freq, radios.radios[i].modulation);

            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new CombinedRadioState
            {
                RadioInfo = radios,
                RadioSendingState = player.Sending,
                RadioReceivingState = player.Receiving,
                ClientCountConnected = _session.Clients.Total,
                TunedClients = listeners
            }, Json) + "\n");

            var settings = _session.Settings.Current;
            await _sender.SendAsync(bytes, new IPEndPoint(IPAddress.Loopback, settings.DCSOutgoingInfoPort)); // DCS
            await _sender.SendAsync(bytes, new IPEndPoint(IPAddress.Loopback, settings.DCSOutgoingOtherPort)); // panels
            _session.PassToPrograms(bytes);
        }
        catch (Exception) when (_stopped)
        {
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Could not report the radios to DCS");
        }
    }
}