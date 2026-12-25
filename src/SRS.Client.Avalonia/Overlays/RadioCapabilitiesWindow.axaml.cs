using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using SRS.Client.Core;
using SRS.Client.ViewModels.Overlays;
using SRS.Client.Desktop;

namespace SRS.Client.Avalonia.Overlays;

/// <summary>What the overlay and the cockpit can do in this aircraft.</summary>
public partial class RadioCapabilitiesWindow : Window
{
    private readonly DispatcherTimer _refresh = new() { Interval = TimeSpan.FromSeconds(1) };

    public RadioCapabilitiesWindow(ClientSession session)
    {
        var capabilities = new RadioCapabilitiesViewModel(session, TranslatedOverlayWords.Get());
        DataContext = capabilities;
        InitializeComponent();
        _refresh.Tick += (_, _) => capabilities.Refresh();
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
