using System;
using System.ComponentModel;
using System.Windows.Threading;
using MahApps.Metro.Controls;
using SRS.Client.ViewModels;
using SRS.Client.Core;

namespace SRS.Client.WPF.UI.ClientWindow.ClientList;

public partial class ClientListWindow : MetroWindow
{
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromSeconds(3) };

    public ClientListWindow(ClientSession session)
    {
        InitializeComponent();

        var clients = new ClientListViewModel(session);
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