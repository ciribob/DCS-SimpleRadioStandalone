using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using MahApps.Metro.Controls;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.RadioOverlayWindow;

public partial class RadioCapabilities : MetroWindow
{
    private readonly DispatcherTimer _updateTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    public RadioCapabilities()
    {
        var capabilities = new RadioCapabilitiesViewModel(CurrentClient.Session, TranslatedOverlayWords.Get());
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