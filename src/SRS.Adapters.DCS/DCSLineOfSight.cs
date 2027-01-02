using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using SRS.Client.Core;
using SRS.Client.Net;
using SRS.Protocol.Player;
using SRS.Radios;

namespace SRS.Adapters.DCS;

/// <summary>
///     Asks DCS about the ground between the player and everyone else. DCS looks at one after the other, so each is asked about
///     again as soon as the answer is there.
/// </summary>
internal sealed class DCSLineOfSight : IGameAdapter
{
    // keeps a message below the 8000 bytes or so that DCS can receive
    private const int ClientsPerMessage = 10;
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    // such as after a new mission started
    private static readonly TimeSpan NoAnswer = TimeSpan.FromSeconds(20);

    private static readonly JsonSerializerOptions Json = new() { IncludeFields = true };
    private readonly SemaphoreSlim _answered = new(0, 1);

    // also guards the terrain of the clients, so that no late answer brings back what was forgotten
    private readonly Dictionary<string, (long Number, long AskedAt)> _asked = new();
    private readonly UDPListener _listener;
    private readonly ClientSession _session;
    private readonly CancellationTokenSource _stop = new();
    private long _number;

    public DCSLineOfSight(ClientSession session)
    {
        _session = session;
        _listener = new UDPListener("the DCS line of sight script",
            () => DCSSettings.In(session.Settings).Current.DCSLineOfSightIncomingPort, ReceiveAsync);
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
        var any = false;
        foreach (var result in JsonSerializer.Deserialize<DCSLOSCheckResult[]>(json, Json) ?? [])
            lock (_asked)
            {
                if (result.id == null || !_asked.TryGetValue(result.id, out var asked) || asked.Number != result.seq) continue;

                _asked.Remove(result.id);
                any = true;
                if (_session.Clients.TryGetValue(result.id, out var client))
                    client.Terrain = _session.Player.UsesPositionSource ? null : result.ToTerrain();
            }

        if (any) AskNow();
        return Task.CompletedTask;
    }

    private void AskNow()
    {
        try
        {
            if (_answered.CurrentCount == 0) _answered.Release();
        }
        catch (SemaphoreFullException)
        {
            // somebody else just did
        }
    }

    private async Task AskAsync()
    {
        try
        {
            // or the first answers would be lost
            await _listener.Opened.WaitAsync(_stop.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        using var socket = new UdpClient();
        var dcs = new IPEndPoint(IPAddress.Loopback, DCSSettings.In(_session.Settings).Current.DCSLineOfSightOutgoingPort);

        while (!_stop.IsCancellationRequested)
        {
            DCSLOSCheckRequest[] requests = [];
            try
            {
                requests = Requests();
                foreach (var some in requests.Chunk(ClientsPerMessage))
                    await socket.SendAsync(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(some, Json) + "\n"), dcs, _stop.Token);

                await _answered.WaitAsync(Interval, _stop.Token);
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Could not ask DCS about line of sight");
                // ask again about these
                lock (_asked)
                {
                    foreach (var request in requests) _asked.Remove(request.id);
                }

                await Task.Delay(Interval, _stop.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private DCSLOSCheckRequest[] Requests()
    {
        var clients = _session.Clients.Values.Where(client => client.ClientGuid != _session.Guid).ToList();
        var now = Environment.TickCount64;
        var requests = new List<DCSLOSCheckRequest>();
        lock (_asked)
        {
            var known = clients.Select(client => client.ClientGuid).ToHashSet();
            foreach (var (id, asked) in _asked)
                if (!known.Contains(id) || now - asked.AskedAt >= NoAnswer.TotalMilliseconds)
                    _asked.Remove(id);

            foreach (var client in clients)
            {
                if (!Matters(client))
                {
                    _asked.Remove(client.ClientGuid);
                    client.Terrain = null;
                    continue;
                }

                if (_asked.ContainsKey(client.ClientGuid)) continue;

                _asked[client.ClientGuid] = (++_number, now);
                requests.Add(new DCSLOSCheckRequest
                {
                    id = client.ClientGuid,
                    seq = _number,
                    unitId = client.RadioInfo?.unitId ?? 0,
                    position = client.LatLngPosition!.DeepClone()
                });
            }
        }

        return requests.ToArray();
    }

    /// <summary>Whether we could hear them, as far as that is known without the ground.</summary>
    private bool Matters(RemoteClient client)
    {
        var server = _session.Server.Current;
        var me = _session.Player.Side;
        return server.LineOfSightEnabled && !_session.Player.UsesPositionSource
               && me.LngLngPosition?.IsValid() == true && client.LatLngPosition?.IsValid() == true
               && (!server.CoalitionAudioSecurity || client.Coalition == me.side)
               && (!server.DistanceLimitEnabled || ReceiveDecision.MayBeInRange(me.LngLngPosition, client.LatLngPosition));
    }
}
