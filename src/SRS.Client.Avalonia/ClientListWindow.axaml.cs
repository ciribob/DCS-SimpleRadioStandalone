using System;
using Avalonia.Controls;
using Avalonia.Threading;
using SRS.Client.Core;
using SRS.Client.ViewModels;

namespace SRS.Client.Avalonia;

/// <summary>Everyone on the server, to mute them.</summary>
public partial class ClientListWindow : Window
{
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(3) };

    public ClientListWindow(ClientSession session)
    {
        var clients = new ClientListViewModel(session);
        DataContext = clients;
        InitializeComponent();
        _refresh.Tick += (_, _) => clients.Refresh();
        _refresh.Start();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _refresh.Stop();
    }
}
