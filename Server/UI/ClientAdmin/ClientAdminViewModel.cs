using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using NLog;
using LogManager = NLog.LogManager;

namespace Ciribob.DCS.SimpleRadio.Standalone.Server.UI.ClientAdmin;

public sealed class ClientAdminViewModel : Screen
{
    private static readonly TimeSpan LastTransmissionThreshold = TimeSpan.FromMilliseconds(200);

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly SRSServer _server;
    private readonly DispatcherTimer _updateTimer;
    private int _refreshing;

    public ClientAdminViewModel(SRSServer server)
    {
        _server = server;
        _server.Changed += OnServerChanged;

        DisplayName = "SR Client List";

        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _updateTimer.Tick += _updateTimer_Tick;
    }

    public ObservableCollection<ClientViewModel> Clients { get; } = new();

    // with many players this comes many times a second, so refresh once for all that piled up
    private void OnServerChanged()
    {
        if (Interlocked.Exchange(ref _refreshing, 1) == 0) Execute.BeginOnUIThread(RefreshClients);
    }

    private void RefreshClients()
    {
        Interlocked.Exchange(ref _refreshing, 0);
        var clients = _server.Clients.ToHashSet();
        foreach (var gone in Clients.Where(row => !clients.Contains(row.Client)).ToList())
        {
            Clients.Remove(gone);
            gone.Detach();
        }

        foreach (var row in Clients)
        {
            row.NotifyOfPropertyChange(nameof(row.ClientName));
            clients.Remove(row.Client);
        }

        foreach (var client in clients) Clients.Add(new ClientViewModel(client, _server));
    }

    protected override Task OnActivatedAsync(CancellationToken token)
    {
        _updateTimer?.Start();

        base.OnActivatedAsync(token);
        
        return Task.CompletedTask;
    }

    protected override Task OnDeactivateAsync(bool close, CancellationToken token)
    {
        if (close) _updateTimer?.Stop();

        base.OnDeactivateAsync(close, token);
        
        return Task.CompletedTask;
    }

    private void _updateTimer_Tick(object sender, EventArgs e)
    {
        foreach (var client in Clients)
            if (DateTime.Now - client.Client.LastTransmissionReceived >= LastTransmissionThreshold)
                client.Client.TransmittingFrequency = "---";
    }
}