using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using MahApps.Metro.Controls;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.ServerSettingsWindow;

public partial class ServerSettingsWindow : MetroWindow
{
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    public ServerSettingsWindow()
    {
        InitializeComponent();

        var settings = new ServerSettingsViewModel(CurrentClient.Session);
        DataContext = settings;
        _updateTimer.Tick += (_, _) => settings.Refresh();
        _updateTimer.Start();
    }

    private void CloseButton_OnClick(object sender, RoutedEventArgs e)
    {
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        _updateTimer.Stop();
    }
}