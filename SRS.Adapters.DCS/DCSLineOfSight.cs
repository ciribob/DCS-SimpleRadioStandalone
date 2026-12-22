using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;

/// <summary>Asks DCS how much terrain is between the player and everyone else.</summary>
public sealed class DCSLineOfSight : IGameAdapter
{
    // keeps a message below the 8000 bytes or so that DCS can receive
    private const int ClientsPerMessage = 10;
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private readonly UDPListener _listener;
    private readonly ClientSession _session;
    private readonly CancellationTokenSource _stop = new();

    public DCSLineOfSight(ClientSession session)
    {
        _session = session;
        _listener = new UDPListener("the DCS line of sight script",
            () => session.Settings.Current.DCSLineOfSightIncomingPort, ReceiveAsync);
    }

    public void Start()
    {
        _listener.Start();
        Task.Run(AskAsync);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Dispose();
    }

    private Task ReceiveAsync(string json)
    {
        foreach (var result in JsonSerializer.Deserialize<DCSLosCheckResult[]>(json, Json))
            if (_session.Clients.TryGetValue(result.id, out var client))
                client.LineOfSightLoss = result.los;
        return Task.CompletedTask;
    }

    private async Task AskAsync()
    {
        using var socket = new UdpClient();
        var dcs = new IPEndPoint(IPAddress.Loopback, _session.Settings.Current.DCSLineOfSightOutgoingPort);

        while (!_stop.IsCancellationRequested)
        {
            try
            {
                foreach (var requests in Requests().Chunk(ClientsPerMessage))
                {
                    await socket.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(requests, Json) + "\n"), dcs,
                        _stop.Token);
                    await Task.Delay(Interval, _stop.Token);
                }
            }
            catch (Exception ex) when (!_stop.IsCancellationRequested)
            {
                Logger.Error(ex, "Could not ask DCS about line of sight");
            }
            catch (OperationCanceledException)
            {
            }

            await Task.Delay(Interval, _stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private DCSLosCheckRequest[] Requests()
    {
        if (!_session.Server.Current.LineOfSightEnabled ||
            _session.Player.Side.LngLngPosition?.IsValid() != true) return [];

        return _session.Clients.Values
            .Where(client => client.ClientGuid != _session.Guid && client.LatLngPosition?.IsValid() == true)
            .Select(client => new DCSLosCheckRequest
            {
                id = client.ClientGuid, lat = client.LatLngPosition.lat, lng = client.LatLngPosition.lng,
                alt = client.LatLngPosition.alt
            }).ToArray();
    }
}