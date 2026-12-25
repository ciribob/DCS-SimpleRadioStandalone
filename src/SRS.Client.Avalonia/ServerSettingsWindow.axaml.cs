using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SRS.Client.Core;
using SRS.Client.ViewModels;

namespace SRS.Client.Avalonia;

/// <summary>What the server allows. Nothing can be changed here.</summary>
public partial class ServerSettingsWindow : Window
{
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(1) };

    public ServerSettingsWindow(ClientSession session)
    {
        var settings = new ServerSettingsViewModel(session);
        DataContext = settings;
        InitializeComponent();
        _refresh.Tick += (_, _) => settings.Refresh();
        _refresh.Start();
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _refresh.Stop();
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
