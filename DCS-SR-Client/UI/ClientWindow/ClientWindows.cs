using System;
using System.Windows;
using System.Windows.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Utils;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.AwacsRadioOverlayWindow;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.ClientList;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow;

/// <summary>Opens and closes the other windows, for the main window and for the keys of the overlays.</summary>
public sealed class ClientWindows : IClientWindows
{
    private static readonly TimeSpan KeyDebounce = TimeSpan.FromMilliseconds(500);
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Window _owner;

    private Window _awacsOverlay;
    private long _awacsOverlayKey;
    private Window _clientList;
    private Window _radioOverlay;
    private long _radioOverlayKey;
    private Window _serverSettings;

    public ClientWindows(Window owner)
    {
        _owner = owner;
    }

    public void ToggleRadioOverlay()
    {
        if (_radioOverlay is null or { IsVisible: false }) Close(ref _awacsOverlay); // one overlay at a time
        if (Toggle(ref _radioOverlay, () => new RadioOverlayWindow.RadioOverlayWindow())) ShowOverlay(_radioOverlay);
    }

    public void ToggleAwacsOverlay()
    {
        if (_awacsOverlay is null or { IsVisible: false }) Close(ref _radioOverlay);
        if (Toggle(ref _awacsOverlay, () => new AwaRadioOverlayWindow())) ShowOverlay(_awacsOverlay);
    }

    public void ToggleServerSettings()
    {
        if (Toggle(ref _serverSettings, () => new ServerSettingsWindow.ServerSettingsWindow()))
            ShowOwned(_serverSettings);
    }

    public void ToggleClientList()
    {
        if (Toggle(ref _clientList, () => new ClientListWindow())) ShowOwned(_clientList);
    }

    /// <summary>Closing the overlay would save where it is now.</summary>
    public void ResetRadioOverlay()
    {
        Close(ref _radioOverlay);
        ClientSettingsStore.Instance.Update(s => s with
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
                if (IsNewPress(ref _awacsOverlayKey)) ToggleAwacsOverlay();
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

    private static void ShowOverlay(Window window)
    {
        window.ShowInTaskbar = !ClientSettingsStore.Instance.Current.RadioOverlayTaskbarHide;
        window.Show();
    }

    private void ShowOwned(Window window)
    {
        window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        window.Owner = _owner;
        window.Show();
    }
}