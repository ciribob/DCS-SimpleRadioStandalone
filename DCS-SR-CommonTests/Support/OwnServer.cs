using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;

/// <summary>A server of a test's own, to stop, restart and configure without disturbing the shared one.</summary>
public sealed class OwnServer : IDisposable
{
    public const string ApiKey = "test-key";
    private static readonly string BanFile = Path.Combine(AppContext.BaseDirectory, "banned.txt");
    private readonly string _dir;
    private readonly HttpClient _http = new();
    private readonly ServerState _server;

    public OwnServer(Func<ServerSettings, ServerSettings> settings = null)
    {
        _dir = Path.Combine(Path.GetTempPath(), "srs-own-server-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        ExportFile = Path.Combine(_dir, "clients.json");
        Settings = new ServerSettingsStore(Path.Combine(_dir, "server.cfg"));
        var port = TestServer.FreePort();
        var http = TestServer.FreePort();
        Settings.Update(s => s with
        {
            Port = port, UpnpEnabled = false, HttpServerEnabled = true, HttpServerPort = http,
            HttpServerApiKey = ApiKey, ClientExportFilePath = ExportFile
        });
        if (settings != null) Settings.Update(settings);

        Endpoint = new IPEndPoint(IPAddress.Loopback, port);
        _http.BaseAddress = new Uri($"http://localhost:{http}");
        _server = new ServerState(new Caliburn.Micro.EventAggregator(), Settings);
        WaitUntilListening();
    }

    public ServerSettingsStore Settings { get; }
    public IPEndPoint Endpoint { get; }
    public string ExportFile { get; }

    public void Dispose()
    {
        _server.StopServer();
        Settings.Dispose();
        _http.Dispose();
        Unban("127.0.0.3");
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
        }
    }

    public void Stop()
    {
        _server.StopServer();
    }

    public void Restart()
    {
        _server.HandleAsync(new StartServerMessage(), CancellationToken.None).Wait();
        WaitUntilListening();
    }

    public RawSrsConnection Connect(string from = "127.0.0.1")
    {
        return new RawSrsConnection(from, Endpoint);
    }

    public (HttpStatusCode Status, string Body) Http(string method, string path, string key = ApiKey)
    {
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Headers.Add("X-API-KEY", key);
        using var response = _http.Send(request);
        using var reader = new StreamReader(response.Content.ReadAsStream());
        return (response.StatusCode, reader.ReadToEnd());
    }

    public static List<string> Bans()
    {
        return File.Exists(BanFile) ? File.ReadAllLines(BanFile).ToList() : new List<string>();
    }

    private static void Unban(string ip)
    {
        var bans = Bans();
        if (bans.RemoveAll(line => line.Trim() == ip) > 0) File.WriteAllLines(BanFile, bans);
    }

    private void WaitUntilListening()
    {
        TestServer.WaitFor(() =>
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
        }, "the server to listen");
    }
}
