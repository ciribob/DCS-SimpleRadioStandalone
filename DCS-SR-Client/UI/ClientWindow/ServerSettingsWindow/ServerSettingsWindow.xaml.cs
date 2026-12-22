using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Client;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using MahApps.Metro.Controls;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.ServerSettingsWindow;

/// <summary>
///     Interaction logic for ServerSettingsWindow.xaml
/// </summary>
public partial class ServerSettingsWindow : MetroWindow
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private readonly SyncedServerSettings _serverSettings = CurrentClient.Session.Server;
    private readonly DispatcherTimer _updateTimer;

    public ServerSettingsWindow()
    {
        InitializeComponent();

        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _updateTimer.Tick += UpdateUI;
        _updateTimer.Start();

        UpdateUI(null, null);
    }

    private void UpdateUI(object sender, EventArgs e)
    {
        var settings = _serverSettings;

        try
        {
            SpectatorAudio.Content = settings.Current.SpectatorsAudioDisabled
                ? Properties.Resources.ValueDISABLED
                : Properties.Resources.ValueENABLED;

            CoalitionSecurity.Content = settings.Current.CoalitionAudioSecurity
                ? Properties.Resources.ValueON
                : Properties.Resources.ValueOFF;

            LineOfSight.Content = settings.Current.LineOfSightEnabled
                ? Properties.Resources.ValueON
                : Properties.Resources.ValueOFF;

            Distance.Content = settings.Current.DistanceLimitEnabled
                ? Properties.Resources.ValueON
                : Properties.Resources.ValueOFF;

            RealRadio.Content = settings.Current.RealisticRadioTx
                ? Properties.Resources.ValueON
                : Properties.Resources.ValueOFF;

            RadioRXInterference.Content =
                settings.Current.RealisticRadioRxInterference
                    ? Properties.Resources.ValueON
                    : Properties.Resources.ValueOFF;

            RadioExpansion.Content = settings.Current.RadioExpansion
                ? Properties.Resources.ValueON
                : Properties.Resources.ValueOFF;

            ExternalAWACSMode.Content = settings.Current.ExternalAwacsMode
                ? Properties.Resources.ValueON
                : Properties.Resources.ValueOFF;

            AllowRadioEncryption.Content = settings.Current.RadioEncryptionAllowed
                ? Properties.Resources.ValueON
                : Properties.Resources.ValueOFF;

            StrictRadioEncryption.Content = settings.Current.StrictRadioEncryption
                ? Properties.Resources.ValueON
                : Properties.Resources.ValueOFF;

            TunedClientCount.Content = settings.Current.ShowTunedCount
                ? Properties.Resources.ValueON
                : Properties.Resources.ValueOFF;

            ShowTransmitterName.Content = settings.Current.ShowTransmitterName
                ? Properties.Resources.ValueON
                : Properties.Resources.ValueOFF;
            
            ServerPresetsEnabled.Content = settings.Current.PresetsEnabled
                ? Properties.Resources.ValueENABLED
                : Properties.Resources.ValueDISABLED;
            
            ServerEAMRadioPresetEnabled.Content = settings.Current.ExternalAwacsRadioPresetEnabled
                ? Properties.Resources.ValueENABLED
                : Properties.Resources.ValueDISABLED;
            
            AllowInstructorMode.Content = settings.Current.InstructorModeAllowed
                ? Properties.Resources.ValueENABLED
                : Properties.Resources.ValueDISABLED;

            ServerVersion.Content = CurrentClient.Session.Server.ServerVersion;

            NodeLimit.Content = settings.Current.RetransmissionNodeLimit;
        }
        catch (IndexOutOfRangeException)
        {
            Logger.Warn("Missing Server Option - Connected to old server");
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