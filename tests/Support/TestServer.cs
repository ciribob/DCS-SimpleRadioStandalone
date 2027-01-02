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
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Server.Core;
using SRS.Settings;

namespace SRS.Tests.Support;

/// <summary>
///     One real SRS server per test process, on a free loopback port. Tests share it to stay fast.
/// </summary>
[TestClass]
public static class TestServer
{
    private static readonly object Lock = new();
    private static SRSServer _server;
    private static string _dir;

    public static IPEndPoint Endpoint { get; private set; }

    public static ServerSettingsStore Settings { get; private set; }

    public static ConcurrentDictionary<string, ServerClient> Clients =>
        (ConcurrentDictionary<string, ServerClient>)typeof(SRSServer)
            .GetField("_clients", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(_server);

    public static void EnsureStarted()
    {
        lock (Lock)
        {
            if (_server != null) return;

            _dir = Path.Combine(Path.GetTempPath(), "srs-server-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
            Settings = new ServerSettingsStore(Path.Combine(_dir, "server.cfg"));

            var port = FreePort();
            Endpoint = new IPEndPoint(IPAddress.Loopback, port);
            Settings.Update(s => s with { Port = port, UpnpEnabled = false });

            _server = new SRSServer(Settings);
            _server.Start();
        }
    }

    [AssemblyCleanup]
    public static void Stop()
    {
        _server?.Stop();
        Settings?.Dispose();
        try
        {
            if (_dir != null) Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    internal static int FreePort()
    {
        // TCP and UDP use the same port number, so find one free for both. Not from the ports the system gives to every
        // new connection, which start at 32768 on Linux: another test would soon have it
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var port = Random.Shared.Next(20000, 32000);
            try
            {
                var tcp = new TcpListener(IPAddress.Loopback, port);
                tcp.Start();
                tcp.Stop();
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
public sealed class RawSRSConnection : IDisposable
{
    private readonly TcpClient _tcp;
    private readonly List<NetworkMessage> _received = new();
    private readonly List<string> _lines = new();
    private readonly Thread _reader;
    private readonly NetworkStream _stream;

    /// <param name="from">Local address to connect from; 127.0.0.2 looks like another machine to the server.</param>
    /// <param name="to">The server; the shared one if not given.</param>
    /// <param name="read">False for a client that never reads what the server sends.</param>
    public RawSRSConnection(string from = "127.0.0.1", IPEndPoint to = null, bool read = true)
    {
        if (to == null) TestServer.EnsureStarted();
        _tcp = new TcpClient(new IPEndPoint(IPAddress.Parse(from), 0));
        _tcp.Connect(to ?? TestServer.Endpoint);
        _stream = _tcp.GetStream();
        _reader = new Thread(Read) { IsBackground = true };
        if (read) _reader.Start();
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
            {
                lock (_lines) _lines.Add(line);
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
        }
        catch (IOException)
        {
        }
        catch (ObjectDisposedException)
        {
        }

        Closed = true;
    }

    /// <summary>Everything received so far, as it came.</summary>
    public string[] Lines()
    {
        lock (_lines) return _lines.ToArray();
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

    public static ClientData NewClient(string name, int coalition = 2)
    {
        var radios = new PlayerRadioData { unitId = 0 };
        radios.radios[1] = new RadioData { freq = 251e6, modulation = Modulation.AM };
        return new ClientData
        {
            ClientGuid = ShortGuid.NewGuid(), Name = name, Coalition = coalition, RadioInfo = radios,
            LatLngPosition = new LatLngPosition(),
        };
    }

    /// <summary>Joins the way the real client does: a SYNC carrying our client and a version.</summary>
    public ClientData Join(string name, int coalition = 2, string version = "2.4.1.0")
    {
        var client = NewClient(name, coalition);
        Send(new NetworkMessage { MsgType = NetworkMessage.MessageType.SYNC, Client = client, Version = version });
        WaitFor(m => m.MsgType == NetworkMessage.MessageType.SYNC, $"{name}'s SYNC reply");
        return client;
    }
}
