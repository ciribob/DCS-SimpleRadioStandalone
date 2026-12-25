using Avalonia.Controls;
using SRS.Client.Avalonia.Overlays;
using SRS.Client.Core;
using SRS.Client.Desktop;
using SRS.Client.ViewModels;

namespace SRS.Client.Avalonia;

/// <summary>The other windows of this client.</summary>
public sealed class ClientWindows(Window owner, ClientSession session, IDialogs dialogs)
    : OpenWindows<Window>(AppSettings.In(session.Settings))
{
    public override void UseDarkTheme(bool dark)
    {
        App.UseDarkTheme(dark);
    }

    protected override Window NewRadioOverlay()
    {
        return new RadioOverlayWindow(session, dialogs);
    }

    protected override Window NewAWACSOverlay()
    {
        return new AWACSOverlayWindow(session, dialogs);
    }

    protected override Window NewServerSettings()
    {
        return new ServerSettingsWindow(session);
    }

    protected override Window NewClientList()
    {
        return new ClientListWindow(session);
    }

    protected override bool IsShown(Window window)
    {
        return window.IsVisible && window.WindowState != WindowState.Minimized;
    }

    protected override void Close(Window window)
    {
        window.Close();
    }

    protected override void ShowOverlay(Window window)
    {
        window.ShowInTaskbar = !AppSettings.In(session.Settings).Current.RadioOverlayTaskbarHide;
        window.Show();
    }

    protected override void ShowOwned(Window window)
    {
        window.Show(owner);
    }
}
