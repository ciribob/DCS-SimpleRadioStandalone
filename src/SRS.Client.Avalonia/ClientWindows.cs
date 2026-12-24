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

/// <summary>Opens and closes the other windows. Only the small overlay is there yet; the main window disables the rest.</summary>
public sealed class ClientWindows(ClientSession session) : IClientWindows
{
    private static readonly TimeSpan KeyDebounce = TimeSpan.FromMilliseconds(500);
    private readonly ISettingsStore<AppSettings> _settings = AppSettings.In(session.Settings);
    private long _lastOverlayKey;
    private Window? _radioOverlay;

    public void ToggleRadioOverlay()
    {
        var isOpen = _radioOverlay is { IsVisible: true } && _radioOverlay.WindowState != WindowState.Minimized;
        CloseAll();
        if (isOpen) return;

        _radioOverlay = new RadioOverlayWindow(session) { ShowInTaskbar = !_settings.Current.RadioOverlayTaskbarHide };
        _radioOverlay.Show();
    }

    public void ToggleAWACSOverlay()
    {
    }

    public void ToggleServerSettings()
    {
    }

    public void ToggleClientList()
    {
    }

    /// <summary>Closing the overlay would save where it is now.</summary>
    public void ResetRadioOverlay()
    {
        CloseAll();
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
        if (key != InputBinding.OverlayToggle) return;

        Dispatcher.UIThread.Post(() =>
        {
            var now = MonotonicClock.Ticks;
            if (_lastOverlayKey != 0 && TimeSpan.FromTicks(now - _lastOverlayKey) <= KeyDebounce) return;

            _lastOverlayKey = now;
            ToggleRadioOverlay();
        });
    }

    public void CloseAll()
    {
        _radioOverlay?.Close();
        _radioOverlay = null;
    }
}
