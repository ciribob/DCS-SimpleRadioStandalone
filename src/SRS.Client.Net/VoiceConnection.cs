using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using NLog;
using SRS.Protocol;

namespace SRS.Client.Net;

/// <summary>The voice connection to a server. It pings the server, and starts again if that stops answering.</summary>
public class VoiceConnection
{
    private static readonly TimeSpan PingInterval = TimeSpan.FromSeconds(15);

    /// <summary>Without anything from the server for this long, the connection is made anew.</summary>
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(42);

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private readonly Channel<byte[]> _outgoing =
        Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });

    private readonly byte[] _guidAsciiBytes;
    private CancellationTokenSource? _stopRequest;
    private readonly IPEndPoint _serverEndpoint;
    private bool _started;

    public VoiceConnection(string guid, IPEndPoint endPoint)
    {
        _guidAsciiBytes = Encoding.ASCII.GetBytes(guid);

        _serverEndpoint = endPoint;
    }

    public BlockingCollection<byte[]> EncodedAudio { get; } = new();

    /// <summary>Gets voice packets instead of <see cref="EncodedAudio" />, which grows until someone reads it. Called for one packet at a time.</summary>
    public Action<byte[]>? VoiceReceived { get; init; }


    /// <summary>Voice starts or stops getting through to the server.</summary>
    public event Action<bool>? ReadyChanged;

    public bool Ready
    {
        get => field;
        private set
        {
            if (Interlocked.CompareExchange(ref field, value, !value) != value)
            {
                ReadyChanged?.Invoke(field);
            }
        }
    }

    public void Connect()
    {
        if (!Interlocked.CompareExchange(ref _started, true, false))
        {
            // here, so that a stop right after this is not lost
            _stopRequest = new CancellationTokenSource();
            var stop = _stopRequest.Token;
            _ = Task.Run(() => RunAsync(stop));
        }
    }

    private async Task RunAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
            try
            {
                using var socket = Open();
                using var attempt = CancellationTokenSource.CreateLinkedTokenSource(stop);
                attempt.CancelAfter(Timeout);
                var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                await Task.WhenAll(PingAsync(socket, attempt.Token), ReceiveAsync(socket, answered, attempt),
                    SendAsync(socket, answered.Task, attempt.Token));

                Ready = false;
                if (!stop.IsCancellationRequested) Logger.Error("VoIP Timeout - Recreating VoIP Connection");
            }
            catch (Exception ex)
            {
                Ready = false;
                Logger.Warn(ex, "Unable to open the voice connection");
                await Task.Delay(1000, stop).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }

        while (_outgoing.Reader.TryRead(out _))
        {
        }

        _stopRequest?.Dispose();
        Interlocked.Exchange(ref _started, false);
        Logger.Info("Voice connection stopped");
    }

    private UdpClient Open()
    {
        var socket = new UdpClient();
        try
        {
            socket.Connect(_serverEndpoint);
        }
        catch
        {
            socket.Dispose();
            throw;
        }

        if (OperatingSystem.IsWindows())
            try
            {
                socket.AllowNatTraversal(true);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, "Unable to set NAT traversal for UDP voice socket");
            }

        return socket;
    }

    private async Task PingAsync(UdpClient socket, CancellationToken stop)
    {
        Logger.Info("Pinging Server - Starting");
        while (!stop.IsCancellationRequested)
        {
            var next = PingInterval;
            try
            {
                await socket.SendAsync(_guidAsciiBytes, stop);
            }
            catch (Exception ex) when (!stop.IsCancellationRequested)
            {
                Logger.Warn(ex, "Unable to ping the server");
                next = TimeSpan.FromSeconds(1);
            }
            catch (Exception)
            {
                return;
            }

            await Task.Delay(next, stop).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task ReceiveAsync(UdpClient socket, TaskCompletionSource answered, CancellationTokenSource attempt)
    {
        var stop = attempt.Token;
        var errors = 0;
        while (!stop.IsCancellationRequested)
            try
            {
                var bytes = (await socket.ReceiveAsync(stop)).Buffer;
                errors = 0;
                attempt.CancelAfter(Timeout);
                if (bytes.Length == UDPVoicePacket.GuidLength)
                {
                    if (!Ready) Logger.Info("Received initial Ping Back from Server");
                    Ready = true;
                    answered.TrySetResult();
                }
                else if (Ready && bytes.Length > UDPVoicePacket.GuidLength)
                {
                    if (VoiceReceived != null) VoiceReceived(bytes);
                    else EncodedAudio.Add(bytes);
                }
            }
            catch (Exception ex) when (!stop.IsCancellationRequested)
            {
                // Windows reports here that something we sent didn't arrive
                Logger.Debug(ex, "Error receiving voice");
                if (++errors > 1)
                    await Task.Delay(100, stop).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
            catch (Exception)
            {
                return;
            }
    }

    /// <summary>Packets wait here until the server has answered.</summary>
    private async Task SendAsync(UdpClient socket, Task answered, CancellationToken stop)
    {
        try
        {
            await answered.WaitAsync(stop);
            await foreach (var packet in _outgoing.Reader.ReadAllAsync(stop))
                try
                {
                    await socket.SendAsync(packet, stop);
                }
                catch (Exception ex) when (!stop.IsCancellationRequested)
                {
                    Logger.Warn(ex, "Unable to send a voice packet");
                }
        }
        catch (OperationCanceledException)
        {
            // stopped, or the server stopped answering
        }
    }

    public void RequestStop()
    {
        try
        {
            _stopRequest?.Cancel();
        }
        catch (Exception)
        {
        }
    }

    public bool Send(UDPVoicePacket udpVoicePacket)
    {
        if (udpVoicePacket != null)
            try
            {
                udpVoicePacket.GuidBytes ??= _guidAsciiBytes;
                udpVoicePacket.OriginalClientGuidBytes ??= _guidAsciiBytes;

                return _outgoing.Writer.TryWrite(udpVoicePacket.EncodePacket());
            }
            catch (Exception e)
            {
                Logger.Error(e, "Exception Sending Audio Message");
            }


        return false;
    }
}