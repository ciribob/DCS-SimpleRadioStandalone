using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NLog;
using System;
using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;

public class HttpServer
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ConcurrentDictionary<string, SRClientBase> _connectedClients;
    private readonly bool _enabled;
    private readonly int _port;
    private readonly ServerState _serverState;
    private readonly string _authentication;
    private readonly string _address;

    private HttpListener _listener;
    
    private static readonly string CLIENT_BAN_GUID = "/client/ban/guid";
    private static readonly string CLIENT_BAN_NAME = "/client/ban/name";
    private static readonly string CLIENT_KICK_GUID = "/client/kick/guid";
    private static readonly string CLIENT_KICK_NAME = "/client/kick/name";
    private static readonly string CLIENTS_LIST = "/clients";
    private static readonly string API_HEADER = "X-API-KEY";

    public HttpServer(ConcurrentDictionary<string, SRClientBase> connectedClients, ServerState serverState,
        ServerSettings settings)
    {
        _connectedClients = connectedClients;
        _serverState = serverState;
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
            _listener.Prefixes.Add($"http://{_address}:{_port}/");
            try
            {
                _listener.Start();
            }
            catch (HttpListenerException ex)
            {
                // port in use, or an address Windows wants a reservation for; voice works without the API
                Logger.Error(ex, $"Unable to start the HTTP Server on {_address}:{_port}");
                _listener = null;
                return;
            }

            Logger.Info($"HTTP Server Started on Port: {_port}");
            Logger.Info($"HTTP Server Header {API_HEADER} Required: {_authentication}" );
            _ = ReceiveAsync(_listener);
        }
        else
        {
            Logger.Info("HTTP Server DISABLED on PORT " + _port);
        }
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
                // stopped
                return;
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
    private static string Argument(HttpListenerContext context, string command)
    {
        return Uri.UnescapeDataString(context.Request.Url.AbsolutePath[command.Length..]).TrimStart('/').Trim();
    }

    private void HandleRequest(HttpListenerContext context)
    {
        Logger.Info(
            $"HTTP Request {context?.Request?.Url} {context?.Request?.HttpMethod} from {context?.Request?.RemoteEndPoint}");

        if (context.Request.Url == null)
            return;

        if (context.Request.Headers.Get(API_HEADER) != _authentication)
        {
            context.Response.StatusCode = 401;
            context.Response.StatusDescription = $"Unauthorized - Verify you've sent the Header: {API_HEADER} YOU_API_KEY correctly. The API KEY will be printed in the logs on server startup";
            return;
        }
        
        if (context.Request.HttpMethod == "GET" && context.Request.Url != null &&
            context.Request.Url.AbsolutePath == CLIENTS_LIST)
        {
            var data = new ClientListExport
                { Clients = _connectedClients.Values, ServerVersion = SRSVersion.Current };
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
            if (context.Request.Url.AbsolutePath.StartsWith(CLIENT_BAN_GUID))
            {
                var clientGuid = Argument(context, CLIENT_BAN_GUID);

                if (_connectedClients.TryGetValue(clientGuid, out var client))
                    _serverState.WriteBanIP(client);
                else
                    context.Response.StatusCode = 404;
            }
            else if (context.Request.Url.AbsolutePath.StartsWith(CLIENT_BAN_NAME))
            {
                var clientName = Argument(context, CLIENT_BAN_NAME).ToLowerInvariant();

                foreach (var client in _connectedClients)
                    if (client.Value.Name?.Trim().ToLowerInvariant() == clientName)
                    {
                        _serverState.WriteBanIP(client.Value);
                        context.Response.StatusCode = 200;
                        return;
                    }

                context.Response.StatusCode = 404;
            }
            else if (context.Request.Url.AbsolutePath.StartsWith(CLIENT_KICK_GUID))
            {
                var clientGuid = Argument(context, CLIENT_KICK_GUID);

                if (_connectedClients.TryGetValue(clientGuid, out var client))
                {
                    _serverState.KickClient(client);
                    context.Response.StatusCode = 200;
                }
                else
                {
                    context.Response.StatusCode = 404;
                }
            }
            else if (context.Request.Url.AbsolutePath.StartsWith(CLIENT_KICK_NAME))
            {
                var clientName = Argument(context, CLIENT_KICK_NAME).ToLowerInvariant();

                foreach (var client in _connectedClients)
                    if (client.Value.Name?.Trim().ToLowerInvariant() == clientName)
                    {
                        _serverState.KickClient(client.Value);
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