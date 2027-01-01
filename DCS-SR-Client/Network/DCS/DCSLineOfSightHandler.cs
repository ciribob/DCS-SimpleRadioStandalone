using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Itu;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;

public class DCSLineOfSightHandler
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ConnectedClientsSingleton _clients = ConnectedClientsSingleton.Instance;
    private readonly GlobalSettingsStore _globalSettings = GlobalSettingsStore.Instance;
    private readonly string _guid;
    private const double WorstCaseSensitivityDbm = -110;
    private readonly SyncedServerSettings _serverSettings = SyncedServerSettings.Instance;
    private readonly CancellationTokenSource _stopCts = new();
    private readonly object _outstandingLock = new();
    private readonly Dictionary<string, PendingTerrainRequest> _outstanding = new();
    private readonly TaskCompletionSource<bool> _listenerReady =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SemaphoreSlim _requestWake = new(0, 1);
    private UdpClient _dcsLOSListener;
    private UdpClient _dcsLOSSender;
    private long _sequence;
    private volatile bool _stop;

    private static readonly TimeSpan MaintenanceInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan OutstandingTimeout = TimeSpan.FromSeconds(20);

    private sealed class PendingTerrainRequest
    {
        public PendingTerrainRequest(string clientGuid, long sequence)
        {
            ClientGuid = clientGuid;
            Sequence = sequence;
            SentAt = Environment.TickCount64;
        }

        public string ClientGuid { get; }
        public long Sequence { get; }
        public long SentAt { get; }
    }

    public DCSLineOfSightHandler(string guid)
    {
        _guid = guid;
    }

    public void Start()
    {
        StartDCSLOSListener();
        StartDCSLOSSender();
    }

    private void StartDCSLOSListener()
    {
        Task.Run(async () =>
        {
            UdpClient listener = null;
            while (!_stop && listener == null)
            {
                try
                {
                    var localEp = new IPEndPoint(IPAddress.Any,
                        _globalSettings.GetNetworkSetting(GlobalSettingsKeys.DCSLOSIncomingUDP));
                    listener = new UdpClient(localEp);
                }
                catch (Exception ex)
                {
                    Logger.Warn(ex,
                        $"Unable to bind to the DCS LOS Listner Socket Port: {_globalSettings.GetNetworkSetting(GlobalSettingsKeys.DCSLOSIncomingUDP)}");
                    try
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(500), _stopCts.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        return;
                    }
                }
            }

            if (listener == null) return;
            _dcsLOSListener = listener;
            _listenerReady.TrySetResult(true);

            try
            {
                while (!_stop)
                {
                    try
                    {
                        var result = await listener.ReceiveAsync(_stopCts.Token);
                        ProcessLosResults(result.Buffer);
                    }
                    catch (OperationCanceledException) when (_stop)
                    {
                        break;
                    }
                    catch (Exception) when (_stop)
                    {
                        break;
                    }
                    catch (Exception e)
                    {
                        Logger.Error(e, "Exception Handling DCS Los Result Message");
                    }
                }
            }
            finally
            {
                try
                {
                    listener.Close();
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Exception stoping DCS LOS Result listener");
                }

                _dcsLOSListener = null;
            }
        });
    }

    private void StartDCSLOSSender()
    {
        Task.Run(async () =>
        {
            try
            {
                await _listenerReady.Task.WaitAsync(_stopCts.Token);
            }
            catch (Exception) when (_stop)
            {
                return;
            }

            using var sender = new UdpClient();
            _dcsLOSSender = sender;
            var host = new IPEndPoint(IPAddress.Loopback,
                _globalSettings.GetNetworkSetting(GlobalSettingsKeys.DCSLOSOutgoingUDP));

            try
            {
                SignalRequestWake();

                while (!_stop)
                {
                    try
                    {
                        await _requestWake.WaitAsync(MaintenanceInterval, _stopCts.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }

                    PruneOutstanding();

                    var requests = new List<DCSLosCheckRequest>();
                    try
                    {
                        requests = GenerateDcsLosCheckRequests();

                        //Chunk client list into blocks of 10 to stay below 8000 ish UDP socket limit
                        foreach (var clientSubList in requests.ChunkBy(10))
                        {
                            var byteData =
                                Encoding.UTF8.GetBytes(JsonSerializer.Serialize(clientSubList, new JsonSerializerOptions()
                                {
                                    IncludeFields = true,
                                }) + "\n");

                            await sender.SendAsync(byteData, host, _stopCts.Token);
                        }
                    }
                    catch (Exception) when (_stop)
                    {
                        break;
                    }
                    catch (Exception e)
                    {
                        Logger.Error(e, "Exception Sending DCS LOS Request Message");
                        RemoveOutstanding(requests);
                    }
                }
            }
            finally
            {
                try
                {
                    sender.Close();
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Exception stoping DCS LOS sender");
                }

                _dcsLOSSender = null;
            }
        });
    }

    private static double ClampSeaShare(double seaShare)
    {
        return double.IsFinite(seaShare) ? Math.Clamp(seaShare, 0, 1) : 0;
    }

    private void ProcessLosResults(byte[] bytes)
    {
        var playerInfo =
            JsonSerializer.Deserialize<DCSLosCheckResult[]>(Encoding.UTF8.GetString(
                bytes, 0, bytes.Length), new JsonSerializerOptions() { IncludeFields = true });

        if (playerInfo == null) return;

        var useLotAtc = ClientStateSingleton.Instance.ShouldUseLotATCPosition();
        var completedAny = false;
        foreach (var player in playerInfo)
        {
            lock (_outstandingLock)
            {
                if (!_outstanding.TryGetValue(player.id, out var pending) || pending.Sequence != player.seq)
                    continue;

                _outstanding.Remove(player.id);
                completedAny = true;
                if (!_clients.TryGetValue(player.id, out var client) || pending.ClientGuid != player.id)
                    continue;

                if (useLotAtc)
                {
                    client.TerrainResult = null;
                    continue;
                }

                var seaShare = ClampSeaShare(player.seaShare);
                client.TerrainResult = new TerrainLineOfSightResult(
                    player.clear,
                    player.clear ? null : new GroundPath(player.edge, player.myHeight, player.otherHeight, seaShare),
                    seaShare,
                    player.myPosition,
                    player.theirPosition);
            }
        }

        if (completedAny)
            SignalRequestWake();
    }

    private void SignalRequestWake()
    {
        if (_requestWake.CurrentCount != 0) return;
        try
        {
            _requestWake.Release();
        }
        catch (SemaphoreFullException)
        {
        }
    }

    private void PruneOutstanding()
    {
        var clientIds = new HashSet<string>(_clients.Values.Select(client => client.ClientGuid));
        var now = Environment.TickCount64;
        lock (_outstandingLock)
        {
            var stale = _outstanding
                .Where(entry => !clientIds.Contains(entry.Key) ||
                                now - entry.Value.SentAt >= OutstandingTimeout.TotalMilliseconds)
                .Select(entry => entry.Key)
                .ToList();
            foreach (var clientId in stale)
                _outstanding.Remove(clientId);
        }
    }

    private void RemoveOutstanding(IEnumerable<DCSLosCheckRequest> requests)
    {
        lock (_outstandingLock)
        {
            foreach (var request in requests)
                if (_outstanding.TryGetValue(request.id, out var pending) && pending.Sequence == request.seq)
                    _outstanding.Remove(request.id);
        }
    }

    private void ForgetTerrainResult(SRClientBase client)
    {
        lock (_outstandingLock)
        {
            _outstanding.Remove(client.ClientGuid);
            client.TerrainResult = null;
        }
    }

    private void ForgetAllTerrainResults()
    {
        lock (_outstandingLock)
        {
            _outstanding.Clear();
            foreach (var client in _clients.Values)
                client.TerrainResult = null;
        }
    }

    private List<DCSLosCheckRequest> GenerateDcsLosCheckRequests()
    {
        var clients = _clients.Values.ToList();
        var requests = new List<DCSLosCheckRequest>();
        var playerLocation = ClientStateSingleton.Instance.PlayerCoaltionLocationMetadata;

        if (ClientStateSingleton.Instance.ShouldUseLotATCPosition())
        {
            ForgetAllTerrainResults();
            return requests;
        }

        if (!_serverSettings.GetSettingAsBool(ServerSettingsKeys.LOS_ENABLED)
            || playerLocation == null
            || playerLocation.LngLngPosition == null
            || !playerLocation.LngLngPosition.IsValid())
        {
            ForgetAllTerrainResults();
            return requests;
        }

        var coalitionSecurity = _serverSettings.GetSettingAsBool(ServerSettingsKeys.COALITION_AUDIO_SECURITY);
        var distanceEnabled = _serverSettings.GetSettingAsBool(ServerSettingsKeys.DISTANCE_ENABLED);
        var myPosition = playerLocation.LngLngPosition;

        foreach (var client in clients)
        {
            if (client.ClientGuid == _guid)
                continue;

            if (client.LatLngPosition?.IsValid() != true)
            {
                ForgetTerrainResult(client);
                continue;
            }

            if (coalitionSecurity && client.Coalition != playerLocation.side)
            {
                ForgetTerrainResult(client);
                continue;
            }

            var latLng = client.LatLngPosition;
            if (distanceEnabled)
            {
                var distance = RadioCalculator.CalculateDistanceHaversine(myPosition, latLng);
                var frequency = RadioCalculator.HF_FREQUENCY_LOS_IGNORED;
                var seaDiffraction = P526Diffraction.DiffractionLossDb(
                    distance,
                    frequency,
                    latLng.alt,
                    myPosition.alt,
                    P526TerrainDiffraction.SeaRelativePermittivity,
                    P526TerrainDiffraction.SeaConductivity);
                if (RadioCalculator.ReceivedPowerDbm(distance, frequency) - seaDiffraction <=
                    WorstCaseSensitivityDbm)
                {
                    ForgetTerrainResult(client);
                    continue;
                }
            }

            lock (_outstandingLock)
            {
                if (_outstanding.ContainsKey(client.ClientGuid))
                    continue;
            }

            var seq = Interlocked.Increment(ref _sequence);
            var pending = new PendingTerrainRequest(client.ClientGuid, seq);

            lock (_outstandingLock)
            {
                if (_outstanding.ContainsKey(client.ClientGuid))
                    continue;
                _outstanding[client.ClientGuid] = pending;
            }

            requests.Add(new DCSLosCheckRequest
            {
                id = client.ClientGuid,
                seq = seq,
                unitId = client.RadioInfo?.unitId ?? 0,
                position = latLng.DeepClone()
            });
        }

        return requests;
    }

    internal void Stop()
    {
        _stop = true;
        _stopCts.Cancel();
        lock (_outstandingLock)
            _outstanding.Clear();

        try
        {
            _dcsLOSListener?.Close();
        }
        catch (Exception)
        {
            // ignored
        }

        try
        {
            _dcsLOSSender?.Close();
        }
        catch (Exception)
        {
            // ignored
        }
    }
}
