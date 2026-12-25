using System;
using System.Linq;
using System.Runtime;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using NLog;
using SRS.Adapters.DCS;
using SRS.Audio.Devices;
using SRS.Audio.Devices.MiniAudio;
using SRS.Audio.Devices.Wasapi;
using SRS.Client.Core;
using SRS.Client.Desktop;
using SRS.Client.ViewModels;
using SRS.Input;
using SRS.Input.DirectInput;
using SRS.Input.Linux;
using SRS.Protocol;
using SRS.Settings;
using SRS.Updates;

namespace SRS.Client.Avalonia;

/// <summary>The main window.</summary>
public partial class MainWindow : Window
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly DCSAutoConnect _autoConnect;
    private readonly MainViewModel _main;
    private readonly ISettingsStore<AppSettings> _settings;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private readonly ClientWindows _windows;

    public MainWindow(ISRSClient client, IClientDialogs dialogs, string? host)
    {
        var session = client.Session;
        _settings = AppSettings.In(session.Settings);
        GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
        InitializeComponent();
        Title += " - " + SRSVersion.Current + " (Avalonia)";
        TitleText.Text = Title.ToUpperInvariant();
        if (!OperatingSystem.IsWindows()) UseTitleBarOfTheSystem();

        _windows = new ClientWindows(this, session, dialogs);
        var keys = new DesktopKeys(() => OpenKeys(session.Settings), session, dialogs);
        keys.Pressed += _windows.Press;
        var devices = OpenSoundSystem();

        _main = new MainViewModel(client, new DesktopAudio(devices, keys, session.Settings), dialogs, _windows,
            new CsvFavouriteServerStore(Environment.CurrentDirectory), keys, new GitHubUpdates());
        DataContext = _main;
        _timer.Tick += (_, _) => _main.Refresh();
        _timer.Start();

        _autoConnect = new DCSAutoConnect(() => DCSSettings.In(session.Settings).Current.DCSAutoConnectPort,
            _main.Connection.OfferAsync);
        _autoConnect.Start();
        MoveToSavedPlace();
        _ = _main.CheckForUpdateAsync();

        if (host != null) _ = ConnectLaterAsync(host);
    }

    /// <summary>Elsewhere it can't be replaced, so there would be two.</summary>
    private void UseTitleBarOfTheSystem()
    {
        ExtendClientAreaToDecorationsHint = false;
        TitleBar.IsVisible = false;
        Height -= TitleBar.Height;
    }

    /// <summary>From the tray.</summary>
    public void ShowAgain()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        _timer.Stop();
        _autoConnect.Dispose();
        _main.Close();
        _windows.CloseAll();

        // a minimised window is far outside the screen
        if (WindowState == WindowState.Minimized || !IsVisible) return;

        var unit = Screens.Primary?.Scaling ?? 1;
        _settings.Update(s => s with { ClientX = Position.X / unit, ClientY = Position.Y / unit });
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WindowStateProperty && WindowState == WindowState.Minimized && _settings.Current.MinimiseToTray)
            Hide();
    }

    private async Task ConnectLaterAsync(string address)
    {
        await Task.Delay(2000);
        if (_main.Connection.IsConnected) return;

        Logger.Info($"Received -host={address} argument, connecting to {address}");
        _main.Connection.ServerAddress = address;
        await _main.Connection.ConnectAsync();
    }

    /// <summary>Windows that were on a screen that is gone go back to the first one.</summary>
    private void MoveToSavedPlace()
    {
        WindowStartupLocation = WindowStartupLocation.Manual;
        SavedPlaces.Check(_settings, IsOnScreen, 0, 0);
        Position = ToPixels(_settings.Current.ClientX, _settings.Current.ClientY);
    }

    private IInputBackend OpenKeys(ClientSettingsStore settings)
    {
        if (OperatingSystem.IsWindows())
            return new DirectInputBackend(TryGetPlatformHandle()?.Handle ?? 0, () => settings.Current,
                Environment.CurrentDirectory);
        return OperatingSystem.IsLinux() ? new LinuxInputBackend() : new WindowKeys();
    }

    private static IAudioBackend OpenSoundSystem()
    {
        if (OperatingSystem.IsWindows()) return new WasapiBackend();

        try
        {
            return new MiniAudioBackend();
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "There is no sound: neither PulseAudio, PipeWire nor ALSA can be used");
            return new NullAudioBackend();
        }
    }

    private bool IsOnScreen(double x, double y)
    {
        return Screens.ScreenFromPoint(ToPixels(x, y)) != null;
    }

    /// <summary>Positions are saved as WPF has them: in units of the main screen's scale.</summary>
    private PixelPoint ToPixels(double x, double y)
    {
        var unit = Screens.Primary?.Scaling ?? 1;
        return new PixelPoint((int)Math.Round(x * unit), (int)Math.Round(y * unit));
    }

    private void Title_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
    }

    private void Position_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) _main.ShowPositionCommand.Execute(null);
    }

    private void Favourites_Click(object? sender, RoutedEventArgs e)
    {
        TabControl.SelectedItem = FavouritesTab;
    }

    private void Minimise_Click(object? sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    private void Close_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }
}
