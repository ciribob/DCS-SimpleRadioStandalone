using System;
using System.Net;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;

/// <summary>
///     One connection of a program that already has the sound it sends, and plays none: announcements, or a gateway to
///     another voice system. It needs no settings, and leaves the sound alone. To talk and listen, use SRSClient.
/// </summary>
public sealed class SendOnlyClient
{
    private readonly TaskCompletionSource<bool> _connected = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _lock = new();
    private readonly TCPClientHandler _tcp;
    private readonly UDPVoiceHandler _udp;
    private bool _leaving;

    /// <param name="self">What others see. With its Gateway flag, it can speak for others too.</param>
    /// <param name="voiceReceived">
    ///     Gets the voice packets of others, on the voice thread. Without it they are thrown away.
    /// </param>
    public SendOnlyClient(SRClientBase self, IPEndPoint server, Action<byte[]> voiceReceived = null)
    {
        Server = server;
        _tcp = new TCPClientHandler(self, Clients, new SyncedServerSettings());
        _tcp.StatusChanged += OnStatusChangedAsync;
        _tcp.ClientChanged += (client, there) =>
        {
            ClientChanged?.Invoke(client, there);
            return Task.CompletedTask;
        };
        _udp = new UDPVoiceHandler(self.ClientGuid, server) { VoiceReceived = voiceReceived ?? (_ => { }) };
    }

    public IPEndPoint Server { get; }

    /// <summary>Everyone the server says is there. That can include this client and those it speaks for.</summary>
    public ConnectedClients Clients { get; } = new();

    /// <summary>Whether it worked, once that is known.</summary>
    public Task<bool> Connected => _connected.Task;

    /// <summary>The connection is closed, or could not be made. It can't be used again.</summary>
    public Task Ended => _ended.Task;

    public bool IsConnected => _connected.Task is { IsCompletedSuccessfully: true, Result: true } && !Ended.IsCompleted;

    /// <summary>Whether voice gets through to the server.</summary>
    public bool VoiceReady => _udp.Ready;

    /// <summary>Someone joined or changed (true), or left (false). Raised on the thread of the connection.</summary>
    public event Action<SRClientBase, bool> ClientChanged;

    /// <summary>Returns at once.</summary>
    public void Connect()
    {
        _tcp.TryConnect(Server);
    }

    /// <summary>Leaves the server, or stops connecting. <see cref="Ended" /> tells when that is done.</summary>
    public void Leave()
    {
        lock (_lock)
        {
            _leaving = true;
            _udp.RequestStop();
        }

        _ = _tcp.RequestDisconnectAsync();
    }

    public bool Send(VoiceSender sender, byte[] opus, double[] frequencies, byte[] modulations, byte[] encryptions,
        uint unitId)
    {
        return sender.Send(_udp, opus, frequencies, modulations, encryptions, unitId);
    }

    /// <summary>Adds a client this one speaks for, or changes it. Only for a gateway.</summary>
    internal void Register(SRClientBase client)
    {
        _ = _tcp.UpdateGatewayClientAsync(client, true);
    }

    internal void Unregister(SRClientBase client)
    {
        _ = _tcp.RemoveGatewayClientAsync(client);
    }

    private Task OnStatusChangedAsync(TCPClientStatusMessage status)
    {
        lock (_lock)
        {
            if (status.Connected && !_leaving) _udp.Connect();
            else if (!status.Connected) _udp.RequestStop();
        }

        _connected.TrySetResult(status.Connected);
        if (!status.Connected) _ended.TrySetResult();
        return Task.CompletedTask;
    }
}