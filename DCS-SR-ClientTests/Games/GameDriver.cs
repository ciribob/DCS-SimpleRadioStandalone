using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Net;
using SRS.Adapters.DCS;
using SRS.Adapters.DCS.LotATC;
using SRS.Adapters.DCS.VAICOM;
using SRS.Client.Core;
using SRS.Protocol.Player;
using SRS.Radios.State;
using SRS.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Tests.Games;

/// <summary>
///     Runs what listens to DCS, LotATC, VAICOM and command programs, and plays those programs over UDP. Everything that
///     depends on how the client is built is in here.
/// </summary>
internal sealed class GameDriver : IDisposable
{
    private readonly ConcurrentQueue<(SRClientBase, bool)> _sent = new();
    private readonly UdpClient _socket = new(new IPEndPoint(IPAddress.Loopback, 0));
    private readonly ClientSession _state = CurrentClient.Session;
    private readonly GameLinks _games;

    public GameDriver(Func<ClientSettings, ClientSettings> settings = null)
    {
        var ports = FreePorts(6);
        var from = new ClientSettings
        {
            LastSeenName = "Me", CommandListenerPort = ports[5], AllowRecording = true, DisEntityId = 7
        };
        CurrentSettings.Store.Update(_ => settings == null ? from : settings(from));
        DCSSettings.In(CurrentSettings.Store).Update(_ => new DCSSettings
        {
            DCSIncomingPort = ports[0], DCSIncomingGameGuiPort = ports[1], DCSLineOfSightIncomingPort = ports[2],
            LotATCIncomingPort = ports[3], VaicomIncomingPort = ports[4], DCSOutgoingInfoPort = Port(Info),
            DCSOutgoingOtherPort = Port(Other), DCSLineOfSightOutgoingPort = Port(DCSLineOfSight),
            LotATCOutgoingPort = Port(LotATCLineOfSight), LotATCHeightOffset = 50
        });
        CurrentSettings.Store.Profiles.Update(_ => new ProfileSettings());
        CurrentClient.Session.Server.Decode(new Dictionary<string, string>
        {
            ["LOS_ENABLED"] = "false", ["DISTANCE_ENABLED"] = "false", ["EXTERNAL_AWACS_MODE"] = "true",
            ["COALITION_AUDIO_SECURITY"] = "false", ["SHOW_TUNED_COUNT"] = "true"
        });
        CurrentClient.Session.Clients.Clear();
        Player.Radios.Reset();
        Player.Side.Reset();
        Player.LastSent = 0;
        Player.ExternalAwacsSelected = false;
        Player.GameGuiLastReceived = Player.GameExportLastReceived = Player.LotATCLastReceived = -1;
        _state.Player.IsConnected = true;
        _state.InhibitTransmit(false);
        _state.PlayerChanged += OnPlayerChangedAsync;

        _games = new GameLinks(_state, new DCSAdapter(_state), new LotATCAdapter(_state), new VAICOMAdapter(_state),
            new UDPCommandListener(_state), new WebSocketCommandListener(_state, LotATCAdapter.PortFor));
        _games.Start();
    }

    private static ClientSettings Settings => CurrentSettings.Store.Current;
    private static DCSSettings Ports => DCSSettings.In(CurrentSettings.Store).Current;

    // what the programs receive
    public UdpClient Info { get; } = new(new IPEndPoint(IPAddress.Loopback, 0));
    public UdpClient Other { get; } = new(new IPEndPoint(IPAddress.Loopback, 0));
    public UdpClient DCSLineOfSight { get; } = new(new IPEndPoint(IPAddress.Loopback, 0));
    public UdpClient LotATCLineOfSight { get; } = new(new IPEndPoint(IPAddress.Loopback, 0));

    public PlayerState Player => _state.Player;
    public string Guid => _state.Guid;
    public string Name => _state.Name;
    public string ToolName => _state.AtcToolName;

    public bool TransmitInhibited => _state.TransmitInhibited;

    /// <summary>What was sent to the server: the player, and whether it includes the radios.</summary>
    public List<(SRClientBase Client, bool Full)> Sent => _sent.ToList();

    public static int[] IncomingPorts =>
    [
        Ports.DCSIncomingPort, Ports.DCSIncomingGameGuiPort, Ports.DCSLineOfSightIncomingPort,
        Ports.LotATCIncomingPort, Ports.VaicomIncomingPort, Settings.CommandListenerPort
    ];

    private Task OnPlayerChangedAsync(SRClientBase client, bool full)
    {
        _sent.Enqueue((client, full));
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        Stop();
        _state.PlayerChanged -= OnPlayerChangedAsync;
        _state.Player.IsConnected = false;
        foreach (var socket in new[] { _socket, Info, Other, DCSLineOfSight, LotATCLineOfSight }) socket.Dispose();
    }

    public void Stop()
    {
        _games.Dispose();
    }

    public static void Server(string key, string value)
    {
        CurrentClient.Session.Server.Decode(new Dictionary<string, string> { [key] = value });
    }

    public static RemoteClient OtherClient(string guid, LatLngPosition position)
    {
        return CurrentClient.Session.Clients[guid] = new RemoteClient
            { ClientGuid = guid, Name = guid, LatLngPosition = position };
    }

    // the programs
    public void Export(string json, Func<bool> until) => Send(Ports.DCSIncomingPort, json, until);
    public void GameGui(string json, Func<bool> until) => Send(Ports.DCSIncomingGameGuiPort, json, until);
    public void LineOfSight(string json, Func<bool> until) => Send(Ports.DCSLineOfSightIncomingPort, json, until);
    public void LotATC(string json, Func<bool> until) => Send(Ports.LotATCIncomingPort, json, until);
    public void Vaicom(string json, Func<bool> until) => Send(Ports.VaicomIncomingPort, json, until);
    public void Command(string json, Func<bool> until) => Send(Settings.CommandListenerPort, json, until);

    public static string Receive(UdpClient socket)
    {
        socket.Client.ReceiveTimeout = 5000;
        IPEndPoint from = null;
        return Encoding.UTF8.GetString(socket.Receive(ref from));
    }

    /// <summary>Sends until it had its effect: the listener may not have started yet.</summary>
    private void Send(int port, string json, Func<bool> until)
    {
        var bytes = Encoding.UTF8.GetBytes(json);
        for (var i = 0; i < 50; i++)
        {
            _socket.Send(bytes, bytes.Length, new IPEndPoint(IPAddress.Loopback, port));
            if (SpinWait.SpinUntil(until, 100)) return;
        }

        Assert.Fail($"no effect: {json}");
    }

    private static int Port(UdpClient socket)
    {
        return ((IPEndPoint)socket.Client.LocalEndPoint!).Port;
    }

    private static int[] FreePorts(int count)
    {
        var sockets = Enumerable.Range(0, count).Select(_ => new UdpClient(0)).ToList();
        var ports = sockets.Select(Port).ToArray();
        sockets.ForEach(socket => socket.Dispose());
        return ports;
    }
}