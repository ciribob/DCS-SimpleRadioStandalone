using System;
using System.Threading;
using SRS.Client.ViewModels;
using SRS.Protocol;
using SRS.Settings;
using SRS.Settings.Input;

namespace SRS.Client.Desktop;

/// <summary>
///     Opens and closes the other windows, for the main window and for the keys of the overlays. Make it on the thread of the
///     windows.
/// </summary>
public abstract class OpenWindows<TWindow>(ISettingsStore<AppSettings> settings) : IDesktopWindows where TWindow : class
{
    private static readonly TimeSpan KeyDebounce = TimeSpan.FromMilliseconds(500);
    private readonly SynchronizationContext _ui = SynchronizationContext.Current ?? new SynchronizationContext();
    private TWindow? _awacsOverlay;
    private long _awacsOverlayKey;
    private TWindow? _clientList;
    private TWindow? _radioOverlay;
    private long _radioOverlayKey;
    private TWindow? _serverSettings;

    public void ToggleRadioOverlay()
    {
        if (!IsOpen(_radioOverlay)) Close(ref _awacsOverlay); // one overlay at a time
        if (Toggle(ref _radioOverlay, NewRadioOverlay) is { } window) ShowOverlay(window);
    }

    public void ToggleAWACSOverlay()
    {
        if (!IsOpen(_awacsOverlay)) Close(ref _radioOverlay);
        if (Toggle(ref _awacsOverlay, NewAWACSOverlay) is { } window) ShowOverlay(window);
    }

    public void ToggleServerSettings()
    {
        if (Toggle(ref _serverSettings, NewServerSettings) is { } window) ShowOwned(window);
    }

    public void ToggleClientList()
    {
        if (Toggle(ref _clientList, NewClientList) is { } window) ShowOwned(window);
    }

    /// <summary>Closing the overlay would save where it is now.</summary>
    public void ResetRadioOverlay()
    {
        Close(ref _radioOverlay);
        settings.Update(s => s with
        {
            RadioX = 300, RadioY = 300, RadioWidth = 122, RadioHeight = 270, RadioOpacity = 1.0
        });
    }

    public abstract void UseDarkTheme(bool dark);

    /// <summary>From any thread.</summary>
    public void Press(InputBinding key)
    {
        if (key == InputBinding.OverlayToggle)
            _ui.Post(_ =>
            {
                if (IsNewPress(ref _radioOverlayKey)) ToggleRadioOverlay();
            }, null);
        else if (key == InputBinding.AwacsOverlayToggle)
            _ui.Post(_ =>
            {
                if (IsNewPress(ref _awacsOverlayKey)) ToggleAWACSOverlay();
            }, null);
    }

    public void CloseAll()
    {
        Close(ref _radioOverlay);
        Close(ref _awacsOverlay);
        Close(ref _clientList);
        Close(ref _serverSettings);
    }

    protected abstract TWindow NewRadioOverlay();
    protected abstract TWindow NewAWACSOverlay();
    protected abstract TWindow NewServerSettings();
    protected abstract TWindow NewClientList();

    /// <summary>Whether it can be seen, and isn't minimised.</summary>
    protected abstract bool IsShown(TWindow window);

    protected abstract void Close(TWindow window);
    protected abstract void ShowOverlay(TWindow window);

    /// <summary>It stays above the main window.</summary>
    protected abstract void ShowOwned(TWindow window);

    private static bool IsNewPress(ref long last)
    {
        var now = MonotonicClock.Ticks;
        if (last != 0 && TimeSpan.FromTicks(now - last) <= KeyDebounce) return false;

        last = now;
        return true;
    }

    private bool IsOpen(TWindow? window)
    {
        return window != null && IsShown(window);
    }

    /// <summary>Closes a window that can be seen. Otherwise makes a new one.</summary>
    /// <returns>The new one, which has to be shown.</returns>
    private TWindow? Toggle(ref TWindow? window, Func<TWindow> create)
    {
        var wasOpen = IsOpen(window);
        Close(ref window);
        return wasOpen ? null : window = create();
    }

    private void Close(ref TWindow? window)
    {
        if (window != null) Close(window);
        window = null;
    }
}
