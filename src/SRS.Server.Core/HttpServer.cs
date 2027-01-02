using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;
using NLog;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Settings;

namespace SRS.Server.Core;

internal class HttpServer
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ConcurrentDictionary<string, ServerClient> _connectedClients;
    private readonly bool _enabled;
    private readonly int _port;
    private readonly SRSServer _server;
    private readonly string _authentication;
    private readonly string _address;

    private HttpListener? _listener;
    
    private static readonly string CLIENT_BAN_GUID = "/client/ban/guid";
    private static readonly string CLIENT_BAN_NAME = "/client/ban/name";
    private static readonly string CLIENT_KICK_GUID = "/client/kick/guid";
    private static readonly string CLIENT_KICK_NAME = "/client/kick/name";
    private static readonly string CLIENTS_LIST = "/clients";
    private static readonly string API_HEADER = "X-API-KEY";

    public HttpServer(ConcurrentDictionary<string, ServerClient> connectedClients, SRSServer server,
        ServerSettings settings)
    {
        _connectedClients = connectedClients;
        _server = server;
        _port = settings.HttpServerPort;
        _enabled = settings.HttpServerEnabled;
        _authentication = settings.HttpServerApiKey.Trim();
        _address = settings.HttpServerAddress.Trim();
    }

    public void Start()
    {
        if (_enabled)
        {
            _listener = new HttpListener();
            try
            {
                _listener.Prefixes.Add(Prefix(_address, _port));
                _listener.Start();
            }
            catch (Exception ex) when (ex is HttpListenerException or ArgumentException)
            {
                // port in use, no address, or one Windows wants a reservation for; voice works without the API
                Logger.Error(ex, $"Unable to start the HTTP Server on {_address}:{_port}");
                _listener = null;
                return;
            }

            Logger.Info($"HTTP Server Started on Port: {_port}");
            Logger.Info($"HTTP Server Header {API_HEADER} Required: HTTP_SERVER_API_KEY in server.cfg");
            _ = ReceiveAsync(_listener);
        }
        else
        {
            Logger.Info("HTTP Server DISABLED on PORT " + _port);
        }
    }

    /// <summary>HttpListener refuses 0.0.0.0. Its name for every address is *, which needs an administrator on Windows.</summary>
    internal static string Prefix(string address, int port)
    {
        return $"http://{(address == "0.0.0.0" ? "*" : address)}:{port}/";
    }

    public void Stop()
    {
        if (_listener != null)
        {
            Logger.Info("HTTP Server Stopped on Port " + _port);
            _listener.Close();
            _listener = null;
        }
    }

    private async Task ReceiveAsync(HttpListener listener)
    {
        while (true)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
                if (!listener.IsListening) return;

                Logger.Warn(ex, "Error waiting for a HTTP request");
                await Task.Delay(1000);
                continue;
            }

            try
            {
                HandleRequest(context);
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Error handling HTTP Request");
                try
                {
                    context.Response.StatusCode = 500;
                }
                catch (Exception)
                {
                    // ignored
                }
            }

            try
            {
                context.Response.Close();
            }
            catch (Exception)
            {
                // ignored
            }
        }
    }

    /// <summary>What follows the command in the path, with or without a slash in between.</summary>
    private static string Argument(Uri url, string command)
    {
        return Uri.UnescapeDataString(url.AbsolutePath[command.Length..]).TrimStart('/').Trim();
    }

    private void HandleRequest(HttpListenerContext context)
    {
        Logger.Info(
            $"HTTP Request {context.Request.Url} {context.Request.HttpMethod} from {context.Request.RemoteEndPoint}");

        if (context.Request.Url is not { } url)
            return;

        if (context.Request.Headers.Get(API_HEADER) != _authentication)
        {
            context.Response.StatusCode = 401;
            context.Response.StatusDescription = $"Unauthorized - Verify you've sent the Header: {API_HEADER} YOU_API_KEY correctly. The API KEY is HTTP_SERVER_API_KEY in server.cfg";
            return;
        }
        
        if (context.Request.HttpMethod == "GET" &&
            url.AbsolutePath == CLIENTS_LIST)
        {
            var data = new ClientListExport
                { Clients = _connectedClients.Values.ToList<ClientData>(), ServerVersion = SRSVersion.Protocol };
            var json = data.Encode();

            var output = context.Response.OutputStream;
            using (output)
            {
                context.Response.StatusCode = 200;
                context.Response.ContentType = "application/json";
                var buffer = Encoding.UTF8.GetBytes(json);
                output.Write(buffer, 0, buffer.Length);
                output.Flush();
            }
        }
        else if (context.Request.HttpMethod == "POST")
        {
            if (url.AbsolutePath.StartsWith(CLIENT_BAN_GUID))
            {
                var clientGuid = Argument(url, CLIENT_BAN_GUID);

                if (_connectedClients.TryGetValue(clientGuid, out var client))
                    _server.Ban(client);
                else
                    context.Response.StatusCode = 404;
            }
            else if (url.AbsolutePath.StartsWith(CLIENT_BAN_NAME))
            {
                var clientName = Argument(url, CLIENT_BAN_NAME).ToLowerInvariant();

                foreach (var client in _connectedClients)
                    if (client.Value.Name?.Trim().ToLowerInvariant() == clientName)
                    {
                        _server.Ban(client.Value);
                        context.Response.StatusCode = 200;
                        return;
                    }

                context.Response.StatusCode = 404;
            }
            else if (url.AbsolutePath.StartsWith(CLIENT_KICK_GUID))
            {
                var clientGuid = Argument(url, CLIENT_KICK_GUID);

                if (_connectedClients.TryGetValue(clientGuid, out var client))
                {
                    _server.Kick(client);
                    context.Response.StatusCode = 200;
                }
                else
                {
                    context.Response.StatusCode = 404;
                }
            }
            else if (url.AbsolutePath.StartsWith(CLIENT_KICK_NAME))
            {
                var clientName = Argument(url, CLIENT_KICK_NAME).ToLowerInvariant();

                foreach (var client in _connectedClients)
                    if (client.Value.Name?.Trim().ToLowerInvariant() == clientName)
                    {
                        _server.Kick(client.Value);
                        context.Response.StatusCode = 200;
                        return;
                    }

                context.Response.StatusCode = 404;
            }
            else
            {
                context.Response.StatusCode = 404;
            }
        }
        else
        {
            context.Response.StatusCode = 404;
        }
    }
}