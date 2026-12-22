using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Forms;
using System.Windows.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Managers;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.Favourites;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.ClientSettingsControl.Model;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Utils;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using MahApps.Metro.Controls;
using NLog;
using Application = System.Windows.Application;
using MessageBox = System.Windows.MessageBox;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow;

/// <summary>
///     Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : MetroWindow
{
    //
    // private void InitToolTips()
    // {
    //     ExternalAWACSModePassword.ToolTip = ToolTips.ExternalAWACSModePassword;
    //     ExternalAWACSModeName.ToolTip = ToolTips.ExternalAWACSModeName;
    //     ConnectExternalAWACSMode.ToolTip = ToolTips.ExternalAWACSMode;
    // }
    //

    private readonly DCSAutoConnect _autoConnect;
    private readonly ClientSettingsStore _globalSettings = ClientSettingsStore.Instance;
    private readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly MainViewModel _main;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly ClientWindows _windows;

    public MainWindow()
    {
        GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;

        InitializeComponent();

        // Initialize images/icons
        Images.Init();

        // Initialise sounds
        Sounds.Init();

        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = _globalSettings.Current.ClientX;
        Top = _globalSettings.Current.ClientY;

        Title = Title + " - " + SRSVersion.Current;

        if (_globalSettings.Current.StartMinimised)
        {
            Hide();
            WindowState = WindowState.Minimized;

            Logger.Info("Started DCS SRS Client " + SRSVersion.Current + " minimized");
        }
        else
        {
            Logger.Info("Started DCS SRS Client " + SRSVersion.Current);
        }

        _windows = new ClientWindows(this);
        _main = new MainViewModel(CurrentClient.Client, new WindowsAudio(), new Dialogs(), _windows,
            new CsvFavouriteServerStore(Environment.CurrentDirectory));
        DataContext = _main;

        _timer.Tick += (_, _) => _main.Refresh();
        _timer.Start();

        _autoConnect = new DCSAutoConnect(() => _globalSettings.Current.DCSAutoConnectPort, _main.Connection.OfferAsync);
        _autoConnect.Start();

        //TODO make this a singleton with a callback to check for updates
        var updateStatus = Task.Run(async () => await UpdaterChecker.Instance.CheckForUpdateAsync(_globalSettings.Current.CheckForBetaUpdates));
        updateStatus.Wait();
        var result = updateStatus.Result;
        if (result.UpdateAvailable)
        {
            var choice = TaskDialog.ShowDialog(new()
            {
                Caption = Common.Properties.Resources.MsgBoxUpdateTitle,
                Heading = $"{Common.Properties.Resources.MsgBoxUpdate1} {result.Branch} {Common.Properties.Resources.MsgBoxUpdate2} {result.Branch} {Common.Properties.Resources.MsgBoxUpdate3}",
                Text = $"{Common.Properties.Resources.MsgBoxUpdate4}",
                Icon = TaskDialogIcon.Information,
                Buttons = { TaskDialogButton.Yes, TaskDialogButton.No, TaskDialogButton.Cancel }
            });

            if (choice == TaskDialogButton.Yes)
            {
                try
                {
                    UpdaterChecker.Instance.LaunchUpdater(result.Beta);
                }
                catch (Exception)
                {
                    TaskDialog.ShowDialog(new()
                    {
                        Caption = Common.Properties.Resources.MsgBoxUpdateFailedTitle,
                        Heading = Common.Properties.Resources.MsgBoxUpdateFailed,
                        Icon = TaskDialogIcon.Warning,
                        Buttons = { TaskDialogButton.OK }
                    });

                    Process.Start(new ProcessStartInfo(result.Url)
                        { UseShellExecute = true });
                }
            }
            else if (choice == TaskDialogButton.No)
            {
                Process.Start(new ProcessStartInfo(result.Url)
                    { UseShellExecute = true });
            }
        }


        //TODO move this
        UpdatePresetsFolderLabel();

        InitFlowDocument();

        CheckWindowVisibility();


        var args = Environment.GetCommandLineArgs();

        foreach (var arg in args)
            if (arg.StartsWith("-host="))
            {
                var address = arg.Replace("-host=", "");
                Application.Current.Dispatcher.InvokeAsync(async Task () =>
                {
                    await Task.Delay(2000);

                    try
                    {
                        Logger.Info($"Received -host={address} argument, connecting to {address}");
                        if (_main.Connection.IsConnected)
                        {
                            Logger.Info("Already connected, ignoring it");
                            return;
                        }

                        _main.Connection.ServerAddress = address;
                        await _main.Connection.ConnectAsync();
                    }
                    catch (Exception)
                    {
                        // ignored
                    }
                });

                return;
            }
    }

    private void CheckWindowVisibility()
    {
        if (_globalSettings.Current.DisableWindowVisibilityCheck)
        {
            Logger.Info("Window visibility check is disabled, skipping");
            return;
        }

        var mainWindowX = (int)_globalSettings.Current.ClientX;
        var mainWindowY = (int)_globalSettings.Current.ClientY;
        var radioWindowX = (int)_globalSettings.Current.RadioX;
        var radioWindowY = (int)_globalSettings.Current.RadioY;
        var awacsWindowX = (int)_globalSettings.Current.AwacsX;
        var awacsWindowY = (int)_globalSettings.Current.AwacsY;

        Logger.Info($"Checking window visibility for main client window {{X={mainWindowX},Y={mainWindowY}}}");
        Logger.Info($"Checking window visibility for radio overlay {{X={radioWindowX},Y={radioWindowY}}}");
        Logger.Info($"Checking window visibility for AWACS overlay {{X={awacsWindowX},Y={awacsWindowY}}}");

        // Use WPF's virtual screen bounds so that the check runs in the same
        // DPI-independent coordinate space as the stored window positions.
        var virtualLeft = SystemParameters.VirtualScreenLeft;
        var virtualTop = SystemParameters.VirtualScreenTop;
        var virtualRight = virtualLeft + SystemParameters.VirtualScreenWidth;
        var virtualBottom = virtualTop + SystemParameters.VirtualScreenHeight;

        Logger.Info(
            $"VirtualScreen bounds for visibility check: Left={virtualLeft}, Top={virtualTop}, Right={virtualRight}, Bottom={virtualBottom}");

        bool mainWindowVisible = mainWindowX >= virtualLeft && mainWindowX <= virtualRight &&
                                 mainWindowY >= virtualTop && mainWindowY <= virtualBottom;

        bool radioWindowVisible = radioWindowX >= virtualLeft && radioWindowX <= virtualRight &&
                                  radioWindowY >= virtualTop && radioWindowY <= virtualBottom;

        bool awacsWindowVisible = awacsWindowX >= virtualLeft && awacsWindowX <= virtualRight &&
                                  awacsWindowY >= virtualTop && awacsWindowY <= virtualBottom;

        // Use DPI-independent default positions based on virtual screen origin
        var defaultMainX = (int)(virtualLeft + 50);
        var defaultMainY = (int)(virtualTop + 50);
        var defaultOverlayX = (int)(virtualLeft + 100);
        var defaultOverlayY = (int)(virtualTop + 100);

        if (!mainWindowVisible)
        {
            MessageBox.Show(this,
                Properties.Resources.MsgBoxNotVisibleText,
                Properties.Resources.MsgBoxNotVisible,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            Logger.Warn(
                $"Main client window outside visible area of monitors, resetting position ({mainWindowX},{mainWindowY}) to defaults");

            _globalSettings.Update(s => s with { ClientX = defaultMainX, ClientY = defaultMainY });

            Left = defaultMainX;
            Top = defaultMainY;
        }

        if (!radioWindowVisible)
        {
            MessageBox.Show(this,
                Properties.Resources.MsgBoxNotVisibleText,
                Properties.Resources.MsgBoxNotVisible,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            Logger.Warn(
                $"Radio overlay window outside visible area of monitors, resetting position ({radioWindowX},{radioWindowY}) to defaults");

            EventBus.Instance.PublishOnUIThreadAsync(new CloseRadioOverlayMessage());

            _globalSettings.Update(s => s with { RadioX = defaultOverlayX, RadioY = defaultOverlayY });
        }

        if (!awacsWindowVisible)
        {
            MessageBox.Show(this,
                Properties.Resources.MsgBoxNotVisibleText,
                Properties.Resources.MsgBoxNotVisible,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            Logger.Warn(
                $"AWACS overlay window outside visible area of monitors, resetting position ({awacsWindowX},{awacsWindowY}) to defaults");

            _globalSettings.Update(s => s with { AwacsX = defaultOverlayX, AwacsY = defaultOverlayY });
        }
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        _timer.Stop();
        _autoConnect.Dispose();
        _main.Close();
        _windows.CloseAll();

        _globalSettings.Update(s => s with { ClientX = Left, ClientY = Top });

        //save window position
        base.OnClosing(e);
    }

    protected override void OnStateChanged(EventArgs e)
    {
        if (WindowState == WindowState.Minimized &&
            _globalSettings.Current.MinimiseToTray) Hide();

        base.OnStateChanged(e);
    }

    private void LaunchAddressTab(object sender, RoutedEventArgs e)
    {
        TabControl.SelectedItem = FavouritesSeversTab;
    }

    private void UpdatePresetsFolderLabel()
    {
        var presetsFolder = _globalSettings.Current.LastPresetsFolder;
        if (!string.IsNullOrWhiteSpace(presetsFolder))
        {
            PresetsFolderLabel.Content = Path.GetFileName(presetsFolder);
            PresetsFolderLabel.ToolTip = presetsFolder;
        }
        else
        {
            PresetsFolderLabel.Content = "(default)";
            PresetsFolderLabel.ToolTip = Directory.GetCurrentDirectory();
        }
    }

    private void PresetsFolderBrowseButton_Click(object sender, RoutedEventArgs e)
    {
        var selectPresetsFolder = new FolderBrowserDialog();
        selectPresetsFolder.SelectedPath = PresetsFolderLabel.ToolTip.ToString();
        if (selectPresetsFolder.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            _globalSettings.Update(s => s with { LastPresetsFolder = selectPresetsFolder.SelectedPath });
            UpdatePresetsFolderLabel();
        }
    }

    private void PresetsFolderResetButton_Click(object sender, RoutedEventArgs e)
    {
        _globalSettings.Update(s => s with { LastPresetsFolder = string.Empty });
        UpdatePresetsFolderLabel();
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
