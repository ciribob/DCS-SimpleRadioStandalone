using System;
using System.Net;
using System.Threading.Tasks;
using SRS.Protocol.Player;

namespace SRS.Client.Net;

/// <summary>
///     One connection of a program that already has the sound it sends, and plays none: announcements, or a gateway to
///     another voice system. It needs no settings, and leaves the sound alone. To talk and listen, use SRSClient.
/// </summary>
public sealed class SendOnlyClient
{
    private readonly TaskCompletionSource<bool> _connected = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object _lock = new();
    private readonly TaskCompletionSource _synchronised = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ServerConnection _tcp;
    private readonly VoiceConnection _udp;
    private bool _leaving;

    /// <param name="self">What others see. With its Gateway flag, it can speak for others too.</param>
    /// <param name="voiceReceived">
    ///     Gets the voice packets of others, on the voice thread. Without it they are thrown away.
    /// </param>
    public SendOnlyClient(ClientData self, IPEndPoint server, Action<byte[]>? voiceReceived = null)
    {
        Server = server;
        _tcp = new ServerConnection(self, Clients, new SyncedServerSettings());
        _tcp.StatusChanged += OnStatusChangedAsync;
        _tcp.Synchronised += () =>
        {
            _synchronised.TrySetResult();
            return Task.CompletedTask;
        };
        _tcp.ClientChanged += (client, there) =>
        {
            ClientChanged?.Invoke(client, there);
            return Task.CompletedTask;
        };
        _udp = new VoiceConnection(self.ClientGuid, server) { VoiceReceived = voiceReceived ?? (_ => { }) };
    }

    public IPEndPoint Server { get; }

    /// <summary>Everyone the server says is there. That can include this client and those it speaks for.</summary>
    public ConnectedClients Clients { get; } = new();

    /// <summary>Whether it worked, once that is known.</summary>
    public Task<bool> Connected => _connected.Task;

    /// <summary>The connection is closed, or could not be made. It can't be used again.</summary>
    public Task Ended => _ended.Task;

    public bool IsConnected => _connected.Task is { IsCompletedSuccessfully: true, Result: true } && !Ended.IsCompleted;

    /// <summary>
    ///     The server has accepted this client and told it its rules. One that refuses it closes the connection instead, so
    ///     then this never completes.
    /// </summary>
    internal Task Synchronised => _synchronised.Task;

    /// <summary>Whether voice gets through to the server.</summary>
    public bool VoiceReady => _udp.Ready;

    /// <summary>Someone joined or changed (true), or left (false). Raised on the thread of the connection.</summary>
    public event Action<ClientData, bool>? ClientChanged;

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
        // or it would all be sent late, once the server answers
        return VoiceReady && sender.Send(_udp, opus, frequencies, modulations, encryptions, unitId);
    }

    /// <summary>Adds a client this one speaks for, or changes it. Only for a gateway.</summary>
    internal void Register(ClientData client)
    {
        _ = _tcp.UpdateGatewayClientAsync(client, true);
    }

    internal void Unregister(ClientData client)
    {
        _ = _tcp.RemoveGatewayClientAsync(client);
    }

    private Task OnStatusChangedAsync(ConnectionStatus status)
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