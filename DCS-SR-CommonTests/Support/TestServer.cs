using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;

/// <summary>
///     One real SRS server per test process, on a free loopback port. The server still relies on
///     process-wide singletons (settings, client list), so it can't be started twice; tests share it.
/// </summary>
[TestClass]
public static class TestServer
{
    private static readonly object Lock = new();
    private static ServerState _server;
    private static string _dir;

    public static IPEndPoint Endpoint { get; private set; }

    public static ServerSettingsStore Settings => ServerSettingsStore.Instance;

    public static ConcurrentDictionary<string, SRClientBase> Clients =>
        (ConcurrentDictionary<string, SRClientBase>)typeof(ServerState)
            .GetField("_connectedClients", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(_server);

    public static void EnsureStarted()
    {
        lock (Lock)
        {
            if (_server != null) return;

            _dir = Path.Combine(Path.GetTempPath(), "srs-server-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            ServerSettingsStore.CFG_FILE_NAME = Path.Combine(_dir, "server.cfg");

            var port = FreePort();
            Endpoint = new IPEndPoint(IPAddress.Loopback, port);
            Settings.SetServerSetting(ServerSettingsKeys.SERVER_PORT, port.ToString());
            Settings.SetServerSetting(ServerSettingsKeys.UPNP_ENABLED, false);
            Settings.SetGeneralSetting(ServerSettingsKeys.COALITION_AUDIO_SECURITY, false);

            _server = new ServerState(new Caliburn.Micro.EventAggregator()); // as ServerCommandLine does
            WaitFor(CanConnect, "the server to listen");
        }
    }

    [AssemblyCleanup]
    public static void Stop()
    {
        _server?.StopServer();
        try
        {
            if (_dir != null) Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    private static bool CanConnect()
    {
        try
        {
            using var c = new TcpClient();
            c.Connect(Endpoint);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private static int FreePort()
    {
        // TCP and UDP use the same port number, so find one free for both
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var tcp = new TcpListener(IPAddress.Loopback, 0);
            tcp.Start();
            var port = ((IPEndPoint)tcp.LocalEndpoint).Port;
            tcp.Stop();
            try
            {
                using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, port));
                return port;
            }
            catch (SocketException)
            {
            }
        }

        throw new InvalidOperationException("no free port");
    }

    public static void WaitFor(Func<bool> condition, string what, int ms = 10000)
    {
        var sw = Stopwatch.StartNew();
        while (!condition())
        {
            if (sw.ElapsedMilliseconds > ms) Assert.Fail($"Timed out waiting for {what}");
            Thread.Sleep(20);
        }
    }
}

/// <summary>
///     A bare TCP connection speaking SRS's newline-delimited JSON, with no client code behind it.
///     Lets tests send exactly what any third-party or hostile client could.
/// </summary>
public sealed class RawSrsConnection : IDisposable
{
    private readonly TcpClient _tcp;
    private readonly List<NetworkMessage> _received = new();
    private readonly Thread _reader;
    private readonly NetworkStream _stream;

    /// <param name="from">Local address to connect from; 127.0.0.2 looks like another machine to the server.</param>
    public RawSrsConnection(string from = "127.0.0.1")
    {
        TestServer.EnsureStarted();
        _tcp = new TcpClient(new IPEndPoint(IPAddress.Parse(from), 0));
        _tcp.Connect(TestServer.Endpoint);
        _stream = _tcp.GetStream();
        _reader = new Thread(Read) { IsBackground = true };
        _reader.Start();
    }

    public bool Closed { get; private set; }

    public void Dispose()
    {
        _tcp.Dispose();
    }

    private void Read()
    {
        var reader = new StreamReader(_stream, Encoding.UTF8);
        try
        {
            string line;
            while ((line = reader.ReadLine()) != null)
                try
                {
                    var msg = NetworkMessage.Decode(line);
                    lock (_received)
                    {
                        _received.Add(msg);
                    }
                }
                catch (Exception)
                {
                    // ignore lines we can't parse
                }
        }
        catch (IOException)
        {
        }
        catch (ObjectDisposedException)
        {
        }

        Closed = true;
    }

    /// <summary>Sends the message as-is, Version included or not (unlike NetworkMessage.Encode).</summary>
    public void Send(NetworkMessage message)
    {
        SendRaw(System.Text.Json.JsonSerializer.Serialize(message,
            new System.Text.Json.JsonSerializerOptions { IncludeFields = true }) + "\n");
    }

    public void SendRaw(string text)
    {
        SendBytes(Encoding.UTF8.GetBytes(text));
    }

    public void SendBytes(byte[] bytes)
    {
        _stream.Write(bytes, 0, bytes.Length);
        _stream.Flush();
    }

    public NetworkMessage WaitFor(Func<NetworkMessage, bool> match, string what, int ms = 5000)
    {
        NetworkMessage found = null;
        TestServer.WaitFor(() =>
        {
            lock (_received)
            {
                found = _received.Find(m => match(m));
            }

            return found != null;
        }, what, ms);
        return found;
    }

    public bool Saw(Func<NetworkMessage, bool> match, int ms)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            lock (_received)
            {
                if (_received.Exists(m => match(m))) return true;
            }

            Thread.Sleep(20);
        }

        return false;
    }

    public static SRClientBase NewClient(string name, int coalition = 2)
    {
        var radios = new PlayerRadioInfoBase { unitId = 0 };
        radios.radios[1] = new RadioBase { freq = 251e6, modulation = Modulation.AM };
        return new SRClientBase
        {
            ClientGuid = ShortGuid.NewGuid(), Name = name, Coalition = coalition, RadioInfo = radios,
            LatLngPosition = new LatLngPosition(),
        };
    }

    /// <summary>Joins the way the real client does: a SYNC carrying our client and a version.</summary>
    public SRClientBase Join(string name, int coalition = 2, string version = "2.4.1.0")
    {
        var client = NewClient(name, coalition);
        Send(new NetworkMessage { MsgType = NetworkMessage.MessageType.SYNC, Client = client, Version = version });
        WaitFor(m => m.MsgType == NetworkMessage.MessageType.SYNC, $"{name}'s SYNC reply");
        return client;
    }
}
