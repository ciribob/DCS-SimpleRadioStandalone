using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Threading;
using MahApps.Metro.Controls;
using NLog;
using SRS.Adapters.DCS;
using SRS.Audio.Devices.Wasapi;
using SRS.Client.Core;
using SRS.Client.Desktop;
using SRS.Client.ViewModels;
using SRS.Client.WPF.Utils;
using SRS.Input.DirectInput;
using SRS.Protocol;
using SRS.Settings;
using SRS.Texts;
using SRS.Updates;

namespace SRS.Client.WPF.UI.ClientWindow;

/// <summary>
///     Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : MetroWindow
{
    private readonly DCSAutoConnect _autoConnect;
    private readonly ISettingsStore<AppSettings> _settings;
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly MainViewModel _main;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly ClientWindows _windows;

    /// <param name="host">A server to connect to, or null.</param>
    public MainWindow(ISRSClient client, string host)
    {
        var session = client.Session;
        _settings = AppSettings.In(session.Settings);
        GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;

        InitializeComponent();

        // Initialize images/icons
        Images.Init();

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = _settings.Current.ClientX;
        Top = _settings.Current.ClientY;

        Title = Title + " - " + SRSVersion.Current;

        if (_settings.Current.StartMinimised)
        {
            Hide();
            WindowState = WindowState.Minimized;

            Logger.Info("Started DCS SRS Client " + SRSVersion.Current + " minimized");
        }
        else
        {
            Logger.Info("Started DCS SRS Client " + SRSVersion.Current);
        }

        var dialogs = new Dialogs();
        _windows = new ClientWindows(this, session, dialogs);
        var keys = new DesktopKeys(() => new DirectInputBackend(new WindowInteropHelper(this).Handle,
            () => session.Settings.Current, Environment.CurrentDirectory), session, dialogs);
        keys.Pressed += _windows.Press;
        _main = new MainViewModel(client, new DesktopAudio(new WasapiBackend(), keys, session.Settings), dialogs, _windows,
            new CsvFavouriteServerStore(Environment.CurrentDirectory), keys, new GitHubUpdates());
        DataContext = _main;

        _timer.Tick += (_, _) => _main.Refresh();
        _timer.Start();

        _autoConnect =
            new DCSAutoConnect(() => DCSSettings.In(session.Settings).Current.DCSAutoConnectPort, _main.Connection.OfferAsync);
        _autoConnect.Start();

        _ = _main.CheckForUpdateAsync();

        InitFlowDocument();

        CheckWindowVisibility();


        if (host != null) _ = ConnectLaterAsync(host);
    }

    private async Task ConnectLaterAsync(string address)
    {
        await Task.Delay(2000);
        Logger.Info($"Received -host={address} argument, connecting to {address}");
        if (_main.Connection.IsConnected)
        {
            Logger.Info("Already connected, ignoring it");
            return;
        }

        _main.Connection.ServerAddress = address;
        await _main.Connection.ConnectAsync();
    }

    private void CheckWindowVisibility()
    {
        // in the same units as the saved places, whatever the scale of the screens
        var screens = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
            SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        var moved = SavedPlaces.Check(_settings, (x, y) => screens.Contains((int)x, (int)y), screens.Left, screens.Top);
        Left = _settings.Current.ClientX;
        Top = _settings.Current.ClientY;

        foreach (var _ in moved)
            MessageBox.Show(this, ClientTexts.MsgBoxNotVisibleText, ClientTexts.MsgBoxNotVisible, MessageBoxButton.OK,
                MessageBoxImage.Warning);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _timer.Stop();
        _autoConnect.Dispose();
        _main.Close();
        _windows.CloseAll();

        _settings.Update(s => s with { ClientX = Left, ClientY = Top });

        //save window position
        base.OnClosing(e);
    }

    protected override void OnStateChanged(EventArgs e)
    {
        if (WindowState == WindowState.Minimized &&
            _settings.Current.MinimiseToTray) Hide();

        base.OnStateChanged(e);
    }

    private void LaunchAddressTab(object sender, RoutedEventArgs e)
    {
        TabControl.SelectedItem = FavouritesSeversTab;
    }

    private void InitFlowDocument()
    {
        //make hyperlinks work
        var hyperlinks = WPFElementHelper.GetVisuals(AboutFlowDocument).OfType<Hyperlink>();
        foreach (var link in hyperlinks)
            link.RequestNavigate += (sender, args) =>
            {
                try
                {
                    Process.Start(new ProcessStartInfo(args.Uri.AbsoluteUri)
                        { UseShellExecute = true });
                }
                catch (Exception)
                {
                    // ignored
                }

                args.Handled = true;
            };
    }
}