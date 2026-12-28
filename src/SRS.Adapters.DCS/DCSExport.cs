using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using NLog;
using SRS.Client.Core;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.State;

namespace SRS.Adapters.DCS;

/// <summary>
///     Takes the aircraft's radios from the DCS export script, and reports their state back to the overlay in DCS and to
///     flight panel programs.
/// </summary>
internal sealed class DCSExport : IGameAdapter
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
        _listener = new UDPListener("the DCS export script", () => DCSSettings.In(session.Settings).Current.DCSIncomingPort,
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
        _session.Player.RadioSource.Lost();
    }

    private async Task ReceiveAsync(string json)
    {
        if (JsonSerializer.Deserialize<DCSRadios>(json.Trim(), Json) is not { } message) return;
        Logger.Debug($"Received from DCS: {json}");

        _session.Player.RadioSource.Seen();

        // External AWACS mode has its own name and radios
        if (_session.Player.ExternalAWACSSelected) return;

        if (!string.IsNullOrWhiteSpace(message.Name) && message.Name != "Unknown" && message.Name != _session.Name)
            _session.Name = message.Name;
        await _session.UpdateRadiosAsync(message.ToPlayerRadios());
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

            var sending = player.Sending;
            var shown = DCSRadios.From(radios);
            var names = new Dictionary<string, string>();
            for (var i = 0; i < shown.Radios.Length; i++)
            {
                var receiving = player.Receiving[i];
                shown.Radios[i]?.Show(receiving, sending.IsSending && (sending.SendingOn == i ||
                                                                       (radios.simultaneousTransmission && radios.radios[i].simul)));
                if (receiving is { IsReceiving: true, Sender: { } id } && !string.IsNullOrEmpty(receiving.SentBy))
                    names[id] = receiving.SentBy;
            }

            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new DCSState
            {
                Radios = shown,
                Sending = sending,
                TransmitterNames = names,
                Receiving = Array.ConvertAll(player.Receiving, state => DCSReceivingState.From(state, DateTime.Now)),
                ClientsConnected = _session.Clients.Total,
                TunedClients = listeners
            }, Json) + "\n");

            var ports = DCSSettings.In(_session.Settings).Current;
            await _sender.SendAsync(bytes, new IPEndPoint(IPAddress.Loopback, ports.DCSOutgoingInfoPort)); // DCS
            await _sender.SendAsync(bytes, new IPEndPoint(IPAddress.Loopback, ports.DCSOutgoingOtherPort)); // panels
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