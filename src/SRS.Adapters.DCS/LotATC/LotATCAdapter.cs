using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using SRS.Client.Core;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace SRS.Adapters.DCS.LotATC;

/// <summary>Places a controller without an aircraft where LotATC says, and asks it about line of sight.</summary>
public sealed class LotATCAdapter : IGameAdapter
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly long ServerUpdateInterval = TimeSpan.FromSeconds(5).Ticks;
    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private readonly double _heightOffset;
    private readonly UDPListener _listener;
    private readonly ClientSession _session;
    private readonly CancellationTokenSource _stop = new();
    private long _lastSent;

    public LotATCAdapter(ClientSession session)
    {
        _session = session;
        _heightOffset = DCSSettings.In(session.Settings).Current.LotATCHeightOffset;
        _listener = new UDPListener("LotATC", () => DCSSettings.In(session.Settings).Current.LotATCIncomingPort, ReceiveAsync);
    }

    /// <summary>The port for a message that came in some other way, such as from a web page. Null if it isn't for us.</summary>
    public static int? PortFor(ClientSession session, JsonObject message)
    {
        return message.ContainsKey("controller") || message.ContainsKey("los")
            ? DCSSettings.In(session.Settings).Current.LotATCIncomingPort
            : null;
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

    private async Task ReceiveAsync(string json)
    {
        var message = JsonSerializer.Deserialize<LotATCMessageWrapper>(json, Json);
        if (message?.los?.clientId != null)
        {
            if (_session.Clients.TryGetValue(message.los.clientId, out var client))
                client.LineOfSightLoss = message.los.see ? 0 : 1;
        }
        else if (message?.controller != null)
        {
            await UpdatePositionAsync(message.controller);
        }
    }

    private async Task UpdatePositionAsync(LotATCMessageWrapper.LotATCPosition controller)
    {
        _session.Player.PositionSource.Seen(controller.displayName);
        if (!_session.Player.UsesPositionSource) return;

        _session.Player.UpdatePosition(new LatLngPosition
            { lat = controller.latitude, lng = controller.longitude, alt = controller.altitude + _heightOffset });

        var server = _session.Server.Current;
        if (!server.DistanceLimitEnabled && !server.LineOfSightEnabled) return;
        if (MonotonicClock.Ticks - _lastSent <= ServerUpdateInterval) return;

        _lastSent = MonotonicClock.Ticks;
        await _session.SendPlayerAsync();
    }

    private async Task AskAsync()
    {
        using var socket = new UdpClient();
        var lotATC = new IPEndPoint(IPAddress.Loopback, DCSSettings.In(_session.Settings).Current.LotATCOutgoingPort);

        while (!_stop.IsCancellationRequested)
        {
            try
            {
                foreach (var request in Requests())
                {
                    var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(request, Json) + "\n");
                    await socket.SendAsync(bytes, lotATC, _stop.Token);
                    _session.PassToPrograms(bytes);
                    await Task.Delay(TimeSpan.FromMilliseconds(50), _stop.Token);
                }
            }
            catch (Exception ex) when (!_stop.IsCancellationRequested)
            {
                Logger.Error(ex, "Could not ask LotATC about line of sight");
            }
            catch (OperationCanceledException)
            {
            }

            await Task.Delay(TimeSpan.FromSeconds(2), _stop.Token)
                .ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private LotATCLineOfSightRequest[] Requests()
    {
        var position = _session.Player.Side.LngLngPosition;
        if (!_session.Player.UsesPositionSource || !_session.Server.Current.LineOfSightEnabled ||
            position?.IsValid() != true) return [];

        return _session.Clients.Values
            .Where(client => client.ClientGuid != _session.Guid && client.LatLngPosition?.IsValid() == true)
            .Select(client => new LotATCLineOfSightRequest
            {
                lat1 = position.lat, long1 = position.lng, alt1 = position.alt,
                lat2 = client.LatLngPosition!.lat, long2 = client.LatLngPosition.lng, alt2 = client.LatLngPosition.alt,
                clientId = client.ClientGuid
            }).ToArray();
    }
}