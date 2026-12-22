using System;
using System.ComponentModel;
using System.Windows.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using MahApps.Metro.Controls;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.ClientList;

public partial class ClientListWindow : MetroWindow
{
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromSeconds(3) };

    public ClientListWindow()
    {
        InitializeComponent();

        var clients = new ClientListViewModel(CurrentClient.Session);
        DataContext = clients;
        _updateTimer.Tick += (_, _) => clients.Refresh();
        _updateTimer.Start();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        _updateTimer.Stop();
    }
}