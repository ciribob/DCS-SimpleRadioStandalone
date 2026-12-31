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
    private UdpClient _dcsLOSListener;
    private UdpClient _dcsLOSSender;
    private long _sequence;
    private volatile bool _stop;

    private static readonly TimeSpan BatchTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromSeconds(1);

    private sealed class PendingTerrainRequest
    {
        public PendingTerrainRequest(string clientGuid, LatLngPosition myPosition, LatLngPosition theirPosition)
        {
            ClientGuid = clientGuid;
            MyPosition = myPosition;
            TheirPosition = theirPosition;
        }

        public string ClientGuid { get; }
        public LatLngPosition MyPosition { get; }
        public LatLngPosition TheirPosition { get; }
    }

    public DCSLineOfSightHandler(string guid)
    {
        _guid = guid;
    }

    public void Start()
    {
        StartDCSLOSLoop();
    }

    // One loop owns both sockets: send a batch, wait for its results, then send the next batch.
    private void StartDCSLOSLoop()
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

            using var sender = new UdpClient();
            _dcsLOSSender = sender;
            var host = new IPEndPoint(IPAddress.Loopback,
                _globalSettings.GetNetworkSetting(GlobalSettingsKeys.DCSLOSOutgoingUDP));

            try
            {
                while (!_stop)
                {
                    try
                    {
                        var pending = new Dictionary<long, PendingTerrainRequest>();
                        var clientsList = GenerateDcsLosCheckRequests(pending);

                        if (clientsList.Count > 0)
                        {
                            //Chunk client list into blocks of 10 to stay below 8000 ish UDP socket limit
                            var splitList = clientsList.ChunkBy(10);
                            foreach (var clientSubList in splitList)
                            {
                                var byteData =
                                    Encoding.UTF8.GetBytes(JsonSerializer.Serialize(clientSubList, new JsonSerializerOptions()
                                    {
                                        IncludeFields = true,
                                    }) + "\n");

                                await sender.SendAsync(byteData, host, _stopCts.Token);
                            }

                            using var batchCts = CancellationTokenSource.CreateLinkedTokenSource(_stopCts.Token);
                            batchCts.CancelAfter(BatchTimeout);
                            try
                            {
                                while (pending.Count > 0)
                                {
                                    var result = await listener.ReceiveAsync(batchCts.Token);
                                    ProcessLosResults(result.Buffer, pending);
                                }
                            }
                            catch (OperationCanceledException) when (!_stop)
                            {
                                // Batch timed out. Late results will not match the next batch's sequence numbers.
                            }
                        }
                    }
                    catch (Exception) when (_stop)
                    {
                        break;
                    }
                    catch (Exception e)
                    {
                        Logger.Error(e, "Exception in DCS LOS request loop");
                    }

                    try
                    {
                        await Task.Delay(RefreshInterval, _stopCts.Token);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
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

                try
                {
                    sender.Close();
                }
                catch (Exception e)
                {
                    Logger.Error(e, "Exception stoping DCS LOS sender");
                }

                _dcsLOSListener = null;
                _dcsLOSSender = null;
            }
        });
    }

    private void ProcessLosResults(byte[] bytes, Dictionary<long, PendingTerrainRequest> pending)
    {
        var playerInfo =
            JsonSerializer.Deserialize<DCSLosCheckResult[]>(Encoding.UTF8.GetString(
                bytes, 0, bytes.Length), new JsonSerializerOptions() { IncludeFields = true });

        if (playerInfo == null) return;

        var invalidClientIds = new HashSet<string>();
        foreach (var player in playerInfo)
        {
            if (!pending.Remove(player.seq, out var request)) continue;

            if (!_clients.TryGetValue(player.id, out var client))
            {
                invalidClientIds.Add(player.id);
                continue;
            }

            if (request.ClientGuid != player.id) continue;

            if (player.legacy)
            {
                client.TerrainLegacyResult = true;
                client.TerrainIsClear = false;
                client.TerrainGroundPath = null;
                client.TerrainSeaShare = 0;
                client.LineOfSightLoss = (float)player.los;
            }
            else
            {
                client.TerrainLegacyResult = false;
                client.TerrainIsClear = player.clear;
                client.TerrainGroundPath = player.clear
                    ? null
                    : new GroundPath(player.edge, player.myHeight, player.otherHeight, player.sea);
                client.TerrainSeaShare = player.sea;
                client.LineOfSightLoss = 0;
            }

            client.TerrainMyPosition = request.MyPosition;
            client.TerrainTheirPosition = request.TheirPosition;
            client.TerrainResultTicks = DateTime.UtcNow.Ticks;
        }

        if (invalidClientIds.Count == 0) return;

        var keysToRemove = new List<long>();
        foreach (var entry in pending)
            if (invalidClientIds.Contains(entry.Value.ClientGuid))
                keysToRemove.Add(entry.Key);

        foreach (var key in keysToRemove)
            pending.Remove(key);
    }

    private List<DCSLosCheckRequest> GenerateDcsLosCheckRequests(Dictionary<long, PendingTerrainRequest> pending)
    {
        var clients = _clients.Values.ToList();
        var requests = new List<DCSLosCheckRequest>();
        var playerLocation = ClientStateSingleton.Instance.PlayerCoaltionLocationMetadata;

        if (!_serverSettings.GetSettingAsBool(ServerSettingsKeys.LOS_ENABLED)
            || playerLocation == null
            || playerLocation.LngLngPosition == null
            || !playerLocation.LngLngPosition.IsValid())
            return requests;

        var coalitionSecurity = _serverSettings.GetSettingAsBool(ServerSettingsKeys.COALITION_AUDIO_SECURITY);
        var distanceEnabled = _serverSettings.GetSettingAsBool(ServerSettingsKeys.DISTANCE_ENABLED);
        var myPosition = playerLocation.LngLngPosition;

        foreach (var client in clients)
        {
            if (client.LatLngPosition == null
                || !client.LatLngPosition.IsValid()
                || client.ClientGuid == _guid)
                continue;

            if (coalitionSecurity && client.Coalition != playerLocation.side)
                continue;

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
                    continue;
            }

            var seq = Interlocked.Increment(ref _sequence);
            pending[seq] = new PendingTerrainRequest(
                client.ClientGuid,
                new LatLngPosition { lat = myPosition.lat, lng = myPosition.lng, alt = myPosition.alt },
                new LatLngPosition { lat = latLng.lat, lng = latLng.lng, alt = latLng.alt });

            requests.Add(new DCSLosCheckRequest
            {
                id = client.ClientGuid,
                seq = seq,
                lat = latLng.lat,
                lng = latLng.lng,
                alt = latLng.alt
            });
        }

        return requests;
    }

    internal void Stop()
    {
        _stop = true;
        _stopCts.Cancel();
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
