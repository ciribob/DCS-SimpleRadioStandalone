using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using MahApps.Metro.Controls;
using SRS.Client.ViewModels.Overlays;
using SRS.Client.Core;
using SRS.Client.Desktop;

namespace SRS.Client.WPF.UI.ClientWindow.RadioOverlayWindow;

public partial class RadioCapabilities : MetroWindow
{
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    public RadioCapabilities(ClientSession session)
    {
        var capabilities = new RadioCapabilitiesViewModel(session, TranslatedOverlayWords.Get());
        DataContext = capabilities;
        InitializeComponent();

        _updateTimer.Tick += (_, _) => capabilities.Refresh();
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