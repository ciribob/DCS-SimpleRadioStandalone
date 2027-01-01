using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using MahApps.Metro.Controls;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.RadioOverlayWindow;

/// <summary>
///     Interaction logic for RadioCapabilities.xaml
/// </summary>
public partial class RadioCapabilities : MetroWindow
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly DispatcherTimer _updateTimer;


    public RadioCapabilities()
    {
        InitializeComponent();

        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _updateTimer.Tick += UpdateUI;
        _updateTimer.Start();

        UpdateUI(null, null);
    }

    private void UpdateUI(object sender, EventArgs e)
    {
        try
        {
            var controls = AircraftControls.Of(ClientStateSingleton.Instance.DcsPlayerRadioInfo,
                GlobalSettingsStore.Instance.ProfileSettingsStore);

            Desc.Text = controls.Description;
            DCSPTT.Content = controls.PTT;
            DCSRadioSwitch.Content = controls.RadioSwitch;
            DCSIFF.Content = controls.IFF;
            IntercomHotMic.Content = controls.HotMic;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error showing capabilities");
        }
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