using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;

public class UDPVoiceHandler
{
    private static readonly TimeSpan UDP_VOIP_TIMEOUT = TimeSpan.FromSeconds(42); // seconds for timeout before redoing VoIP
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    

    private readonly Channel<byte[]> _outgoing = Channel.CreateUnbounded<byte[]>(new()
    {
        SingleReader = true,
        SingleWriter = false
    });

    public ChannelWriter<byte[]> Outgoing => _outgoing.Writer;
    private readonly string _guid;
    private readonly byte[] _guidAsciiBytes;

    public string Guid => _guid;
    public byte[] GuidAsAsciiBytes => _guidAsciiBytes;
    private CancellationTokenSource _stopRequest;
    private readonly IPEndPoint _serverEndpoint;
    private bool _started;

    public UDPVoiceHandler(string guid, IPEndPoint endPoint)
    {
        _guid = guid;
        _guidAsciiBytes = Encoding.ASCII.GetBytes(guid);

        _serverEndpoint = endPoint;

        Connect();
    }

    private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>(new()
    {
        SingleReader = true,
        SingleWriter = true
    });

    public ChannelReader<byte[]> Incoming => _incoming.Reader;


    public bool Ready
    {
        get => field;
        private set
        {
            if (Interlocked.CompareExchange(ref field, value, !value) != value)
            {
                EventBus.Instance.PublishOnUIThreadAsync(new VOIPStatusMessage(field));
            }
        }
    }

    private void Connect()
    {
        if (!Interlocked.CompareExchange(ref _started, true, false))
        {
            Task.Run(StartUDPAsync);
        }
    }

    private UdpClient SetupListener()
    {
        Ready = false;
        var listener = new UdpClient();
        listener.Connect(_serverEndpoint);

        if (OperatingSystem.IsWindows())
        {
            try
            {
                listener.AllowNatTraversal(true);
            }
            catch (Exception ex)
            {
                Logger.Warn(ex, $"Unable to set NAT traversal for UDP voice socket");
            }
        }

        return listener;
    }

    private void CloseListener(UdpClient listener)
    {
        Ready = false;
        try
        {
            using (listener)
            {
                listener.Close();
            }
        }
        catch (Exception e)
        {
            Logger.Warn(e, "Failed to close listener");
        }
    }

    private async Task StartUDPAsync()
    {
        using (_stopRequest = new CancellationTokenSource())
        {
            var token = _stopRequest.Token;
            var listener = SetupListener();

            // Send a first ping to check connectivity.
            Logger.Info($"Pinging Server - Starting");
            var pingInterval = TimeSpan.FromSeconds(15);
            var outgoingReader = _outgoing.Reader;

            // Initial states to avoid null checks and also avoid throwing before we enter the loop.
            var receiveTask = Task.FromException<UdpReceiveResult>(new Exception());
            var pingTask = Task.CompletedTask;
            var timeoutTask = Task.Delay(UDP_VOIP_TIMEOUT, token);
            var writer = _incoming.Writer;
            var outgoingAvailableTask = outgoingReader.WaitToReadAsync().AsTask();
            while (!token.IsCancellationRequested)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if (pingTask.IsCompletedSuccessfully)
                    {
                        // Send ping every 15s.
                        await listener.SendAsync(_guidAsciiBytes, token).ConfigureAwait(false);
                        pingTask = Task.Delay(pingInterval, token);
                    }

                    if (receiveTask.IsCompleted)
                    {
                        if (receiveTask.IsCompletedSuccessfully)
                        {
                            var bytes = receiveTask.Result.Buffer;
                            if (bytes?.Length == 22)
                            {
                                if (!Ready)
                                {
                                    Logger.Info($"Received initial Ping Back from Server");
                                }
                                Ready = true;
                            }
                            else if (Ready && bytes?.Length > 22)
                            {
                                await writer.WriteAsync(bytes, token).ConfigureAwait(false);
                            }

                            // Consider this a valid heartbeat. Reset the clock!
                            timeoutTask = Task.Delay(UDP_VOIP_TIMEOUT, token);
                        }

                        receiveTask = listener.ReceiveAsync(token).AsTask();
                    }

                    if (Ready && outgoingAvailableTask.IsCompletedSuccessfully)
                    {
                        while (outgoingReader.TryRead(out var outgoing))
                        {
                            await listener.SendAsync(outgoing, token).ConfigureAwait(false);
                        }

                        outgoingAvailableTask = outgoingReader.WaitToReadAsync().AsTask();
                    }

                    // Reset the socket on a timeout.
                    if (timeoutTask.IsCompletedSuccessfully)
                    {
                        Logger.Error("VoIP Timeout - Recreating VoIP Connection");

                        CloseListener(listener);
                        listener = SetupListener();
                        pingTask = Task.CompletedTask;
                        timeoutTask = Task.Delay(UDP_VOIP_TIMEOUT, token);
                        receiveTask = listener.ReceiveAsync(token).AsTask();
                    }

                    await Task.WhenAny([timeoutTask, pingTask, receiveTask, outgoingAvailableTask]).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    Logger.Warn(ex, "Voice handler exception");
                    // Reset everything but the timeout.
                    receiveTask = Task.FromException<UdpReceiveResult>(new Exception());
                    pingTask = Task.CompletedTask;
                }
            }

            receiveTask = null;
            outgoingAvailableTask = null;
            pingTask = null;
            timeoutTask = null;

            CloseListener(listener);
            try
            {
                Outgoing.Complete();
            }
            catch (Exception e)
            {
                Logger.Warn(e, "Failed to close channel.");
            }
            
            Interlocked.Exchange(ref _started, false);

            Logger.Info("UDP Voice Handler Thread Stop");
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

    public async ValueTask<bool> SendAsync(UDPVoicePacket udpVoicePacket, bool gatewayClient = false)
    {
        if (udpVoicePacket != null)
        {
            try
            {
                if (!gatewayClient)
                {
                    udpVoicePacket.GuidBytes ??= _guidAsciiBytes;
                    udpVoicePacket.OriginalClientGuidBytes ??= _guidAsciiBytes;
                }

                await Outgoing.WriteAsync(udpVoicePacket.EncodePacket()).ConfigureAwait(false);

                return true;
            }
            catch (Exception e)
            {
                Logger.Error(e, "Exception Sending Audio Message");
            }
        }

        return false;
    }
}