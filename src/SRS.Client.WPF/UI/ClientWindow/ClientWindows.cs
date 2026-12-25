using System;
using System.Windows;
using System.Windows.Threading;
using SRS.Client.Core;
using SRS.Client.ViewModels;
using SRS.Client.WPF.UI.ClientWindow.AWACSRadioOverlayWindow;
using SRS.Client.WPF.UI.ClientWindow.ClientList;
using SRS.Client.WPF.Utils;
using SRS.Protocol;
using SRS.Settings;
using SRS.Settings.Input;

namespace SRS.Client.WPF.UI.ClientWindow;

/// <summary>Opens and closes the other windows, for the main window and for the keys of the overlays.</summary>
public sealed class ClientWindows : IClientWindows
{
    private static readonly TimeSpan KeyDebounce = TimeSpan.FromMilliseconds(500);
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly IDialogs _dialogs;
    private readonly Window _owner;

    private Window _awacsOverlay;
    private long _awacsOverlayKey;
    private Window _clientList;
    private Window _radioOverlay;
    private long _radioOverlayKey;
    private Window _serverSettings;
    private readonly ClientSession _session;
    private readonly ISettingsStore<AppSettings> _settings;

    public ClientWindows(Window owner, ClientSession session, IDialogs dialogs)
    {
        _dialogs = dialogs;
        _session = session;
        _settings = AppSettings.In(session.Settings);
        _owner = owner;
    }

    public void ToggleRadioOverlay()
    {
        if (_radioOverlay is null or { IsVisible: false }) Close(ref _awacsOverlay); // one overlay at a time
        if (Toggle(ref _radioOverlay, () => new RadioOverlayWindow.RadioOverlayWindow(_session, _dialogs))) ShowOverlay(_radioOverlay);
    }

    public void ToggleAWACSOverlay()
    {
        if (_awacsOverlay is null or { IsVisible: false }) Close(ref _radioOverlay);
        if (Toggle(ref _awacsOverlay, () => new AwaRadioOverlayWindow(_session, _dialogs))) ShowOverlay(_awacsOverlay);
    }

    public void ToggleServerSettings()
    {
        if (Toggle(ref _serverSettings, () => new ServerSettingsWindow.ServerSettingsWindow(_session)))
            ShowOwned(_serverSettings);
    }

    public void ToggleClientList()
    {
        if (Toggle(ref _clientList, () => new ClientListWindow(_session))) ShowOwned(_clientList);
    }

    /// <summary>Closing the overlay would save where it is now.</summary>
    public void ResetRadioOverlay()
    {
        Close(ref _radioOverlay);
        _settings.Update(s => s with
        {
            RadioX = 300, RadioY = 300, RadioWidth = 122, RadioHeight = 270, RadioOpacity = 1.0
        });
    }

    public void UseDarkTheme(bool dark)
    {
        ThemeHelper.ApplyTheme(dark);
    }

    /// <summary>From any thread.</summary>
    public void Press(InputBinding key)
    {
        if (key == InputBinding.OverlayToggle)
            _dispatcher.BeginInvoke(() =>
            {
                if (IsNewPress(ref _radioOverlayKey)) ToggleRadioOverlay();
            });
        else if (key == InputBinding.AwacsOverlayToggle)
            _dispatcher.BeginInvoke(() =>
            {
                if (IsNewPress(ref _awacsOverlayKey)) ToggleAWACSOverlay();
            });
    }

    public void CloseAll()
    {
        Close(ref _radioOverlay);
        Close(ref _awacsOverlay);
        Close(ref _clientList);
        Close(ref _serverSettings);
    }

    private static bool IsNewPress(ref long last)
    {
        var now = MonotonicClock.Ticks;
        if (last != 0 && TimeSpan.FromTicks(now - last) <= KeyDebounce) return false;

        last = now;
        return true;
    }

    /// <summary>Closes a window that can be seen. Otherwise makes a new one, which is not shown yet.</summary>
    private static bool Toggle(ref Window window, Func<Window> create)
    {
        var isOpen = window is { IsVisible: true } && window.WindowState != WindowState.Minimized;
        Close(ref window);
        if (isOpen) return false;

        window = create();
        return true;
    }

    private static void Close(ref Window window)
    {
        window?.Close();
        window = null;
    }

    private void ShowOverlay(Window window)
    {
        window.ShowInTaskbar = !_settings.Current.RadioOverlayTaskbarHide;
        window.Show();
    }

    private void ShowOwned(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        window.Owner = _owner;
        window.Show();
    }
}