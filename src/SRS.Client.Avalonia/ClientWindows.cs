using System;
using Avalonia.Controls;
using Avalonia.Threading;
using SRS.Client.Avalonia.Overlays;
using SRS.Client.Core;
using SRS.Client.ViewModels;
using SRS.Protocol;
using SRS.Settings;
using SRS.Settings.Input;

namespace SRS.Client.Avalonia;

/// <summary>Opens and closes the other windows, for the main window and for the keys of the overlays.</summary>
public sealed class ClientWindows(Window owner, ClientSession session, IDialogs dialogs) : IClientWindows
{
    private static readonly TimeSpan KeyDebounce = TimeSpan.FromMilliseconds(500);
    private readonly ISettingsStore<AppSettings> _settings = AppSettings.In(session.Settings);
    private Window? _awacsOverlay;
    private long _awacsOverlayKey;
    private Window? _clientList;
    private Window? _radioOverlay;
    private long _radioOverlayKey;
    private Window? _serverSettings;

    public void ToggleRadioOverlay()
    {
        if (!IsOpen(_radioOverlay)) Close(ref _awacsOverlay); // one overlay at a time
        if (Toggle(ref _radioOverlay, () => new RadioOverlayWindow(session, dialogs))) ShowOverlay(_radioOverlay!);
    }

    public void ToggleAWACSOverlay()
    {
        if (!IsOpen(_awacsOverlay)) Close(ref _radioOverlay);
        if (Toggle(ref _awacsOverlay, () => new AWACSOverlayWindow(session, dialogs))) ShowOverlay(_awacsOverlay!);
    }

    public void ToggleServerSettings()
    {
        if (Toggle(ref _serverSettings, () => new ServerSettingsWindow(session))) _serverSettings!.Show(owner);
    }

    public void ToggleClientList()
    {
        if (Toggle(ref _clientList, () => new ClientListWindow(session))) _clientList!.Show(owner);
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
        App.UseDarkTheme(dark);
    }

    /// <summary>From any thread.</summary>
    public void Press(InputBinding key)
    {
        if (key == InputBinding.OverlayToggle)
            Dispatcher.UIThread.Post(() =>
            {
                if (IsNewPress(ref _radioOverlayKey)) ToggleRadioOverlay();
            });
        else if (key == InputBinding.AwacsOverlayToggle)
            Dispatcher.UIThread.Post(() =>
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

    private static bool IsOpen(Window? window)
    {
        return window is { IsVisible: true } && window.WindowState != WindowState.Minimized;
    }

    /// <summary>Closes a window that can be seen. Otherwise makes a new one, which is not shown yet.</summary>
    private static bool Toggle(ref Window? window, Func<Window> create)
    {
        var wasOpen = IsOpen(window);
        Close(ref window);
        if (wasOpen) return false;

        window = create();
        return true;
    }

    private static void Close(ref Window? window)
    {
        window?.Close();
        window = null;
    }

    private void ShowOverlay(Window window)
    {
        window.ShowInTaskbar = !_settings.Current.RadioOverlayTaskbarHide;
        window.Show();
    }
}
