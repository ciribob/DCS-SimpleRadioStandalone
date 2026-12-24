using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using NLog;

namespace SRS.Client.Core;

/// <summary>
///     Lets web pages work the radios: what they send goes to the UDP port for commands or that of another program, and
///     they get what flight panels and other programs get. Only on this computer, and only for the origins in the settings. Off without any.
/// </summary>
public sealed class WebSocketCommandListener : IGameAdapter
{
    private const int MaxMessage = 65507; // it has to fit in a UDP packet
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private static readonly TimeSpan SendTimeout = TimeSpan.FromMilliseconds(500);
    private readonly ConcurrentDictionary<WebSocket, Channel<byte[]>> _clients = new();
    private readonly Func<ClientSession, JsonObject, int?>? _portFor;
    private readonly ClientSession _session;
    private readonly CancellationTokenSource _stop = new();
    private HttpListener? _listener;

    /// <param name="portFor">The port of another program that a message is for, or null if it is a command.</param>
    public WebSocketCommandListener(ClientSession session, Func<ClientSession, JsonObject, int?>? portFor = null)
    {
        _session = session;
        _portFor = portFor;
    }

    public void Start()
    {
        var settings = _session.Settings.Current;
        var origins = settings.CommandListenerWebSocketOrigins
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (origins.Length == 0) return;

        HttpListener listener;
        try
        {
            listener = _listener = new HttpListener();
            _listener.Prefixes.Add($"http://localhost:{settings.CommandListenerWebSocketPort}/");
            _listener.Start();
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, $"Could not listen to web pages on port {settings.CommandListenerWebSocketPort}");
            _listener = null;
            return;
        }

        _session.SentToPrograms += Send;
        Task.Run(() => AcceptAsync(listener, origins));
    }

    public void Dispose()
    {
        _session.SentToPrograms -= Send;
        _stop.Cancel();
        _listener?.Close();
        foreach (var client in _clients.Keys) client.Abort();
    }

    /// <summary>Never waits: a page that stopped reading must not hold up DCS and the others.</summary>
    private void Send(byte[] message)
    {
        foreach (var queue in _clients.Values) queue.Writer.TryWrite(message);
    }

    private async Task AcceptAsync(HttpListener listener, string[] origins)
    {
        while (!_stop.IsCancellationRequested)
            try
            {
                var context = await listener.GetContextAsync();
                if (!context.Request.IsWebSocketRequest || !context.Request.IsLocal ||
                    !origins.Contains(context.Request.Headers["Origin"]))
                {
                    context.Response.StatusCode = (int)HttpStatusCode.Forbidden;
                    context.Response.Close();
                    continue;
                }

                var socket = (await context.AcceptWebSocketAsync(null)).WebSocket;
                _ = Task.Run(() => ServeAsync(socket));
            }
            catch (Exception) when (_stop.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                Logger.Error(ex, "Could not accept a web page");
            }
    }

    private async Task ServeAsync(WebSocket socket)
    {
        var queue = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(100)
            { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
        _clients[socket] = queue;
        if (_stop.IsCancellationRequested) socket.Abort();

        var sending = SendAsync(socket, queue.Reader);
        try
        {
            await ReceiveAsync(socket);
        }
        catch (Exception ex)
        {
            // pages come and go without saying goodbye
            if (!_stop.IsCancellationRequested) Logger.Debug(ex, "The connection to a web page ended");
        }
        finally
        {
            _clients.TryRemove(socket, out _);
            queue.Writer.TryComplete();
            await sending;
            socket.Dispose();
        }
    }

    private async Task ReceiveAsync(WebSocket socket)
    {
        using var udp = new UdpClient();
        using var message = new MemoryStream();
        var buffer = new byte[8192];

        while (socket.State == WebSocketState.Open)
        {
            message.SetLength(0);
            WebSocketReceiveResult part;
            do
            {
                part = await socket.ReceiveAsync(buffer, _stop.Token);
                if (part.MessageType == WebSocketMessageType.Close)
                {
                    await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, null, _stop.Token);
                    return;
                }

                message.Write(buffer, 0, part.Count);
                if (message.Length > MaxMessage)
                {
                    await socket.CloseOutputAsync(WebSocketCloseStatus.MessageTooBig, null, _stop.Token);
                    return;
                }
            } while (!part.EndOfMessage);

            try
            {
                var bytes = message.ToArray();
                var port = (JsonNode.Parse(bytes) is JsonObject json ? _portFor?.Invoke(_session, json) : null)
                           ?? _session.Settings.Current.CommandListenerPort;
                await udp.SendAsync(bytes, new IPEndPoint(IPAddress.Loopback, port), _stop.Token);
            }
            catch (Exception ex) when (!_stop.IsCancellationRequested)
            {
                Logger.Error(ex, "Could not handle a message from a web page");
            }
        }
    }

    private static async Task SendAsync(WebSocket socket, ChannelReader<byte[]> messages)
    {
        try
        {
            await foreach (var message in messages.ReadAllAsync())
            {
                using var timeout = new CancellationTokenSource(SendTimeout);
                await socket.SendAsync(message, WebSocketMessageType.Text, true, timeout.Token);
            }
        }
        catch (Exception)
        {
            socket.Abort(); // it stopped reading, or has gone
        }
    }
}