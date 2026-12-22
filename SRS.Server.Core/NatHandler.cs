using System;
using System.Threading;
using System.Threading.Tasks;
using NLog;
using SharpOpenNat;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;

/// <summary>Opens the server's port on the router, if it speaks UPnP or NAT-PMP.</summary>
internal sealed class NatHandler
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly CancellationTokenSource _closed = new();
    private readonly Mapping _tcpMapping;
    private readonly Mapping _udpMapping;
    private Task<INatDevice> _opening = Task.FromResult<INatDevice>(null);

    public NatHandler(int port)
    {
        _tcpMapping = new Mapping(Protocol.Tcp, port, port, $"SRS Server TCP - {port}");
        _udpMapping = new Mapping(Protocol.Udp, port, port, $"SRS Server UDP - {port}");
    }

    /// <summary>Finding a router can take 10 seconds, so this doesn't wait for it.</summary>
    public void Open()
    {
        _opening = Task.Run(OpenAsync);
    }

    /// <summary>
    ///     Waits, but not for long: a program that ends right after stopping its server would leave the ports open.
    /// </summary>
    public void Close()
    {
        _closed.Cancel();
        Task.Run(CloseAsync).Wait(TimeSpan.FromSeconds(4));
    }

    private async Task<INatDevice> OpenAsync()
    {
        INatDevice device = null;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(10));
            device = await OpenNat.Discoverer.DiscoverDeviceAsync(PortMapper.Upnp | PortMapper.Pmp, timeout.Token);
            await Task.WhenAll(device.CreatePortMapAsync(_udpMapping, timeout.Token),
                device.CreatePortMapAsync(_tcpMapping, timeout.Token));
        }
        catch (Exception) when (_closed.IsCancellationRequested)
        {
            // stopped before it was open
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Failed to open port with UPNP/NAT");
        }

        return device;
    }

    private async Task CloseAsync()
    {
        try
        {
            var device = await _opening;
            if (device == null) return;

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await Task.WhenAll(device.DeletePortMapAsync(_tcpMapping, timeout.Token),
                device.DeletePortMapAsync(_udpMapping, timeout.Token));
        }
        catch (Exception ex)
        {
            Logger.Warn(ex, "Error closing UPNP/NAT ports.");
        }
    }
}
