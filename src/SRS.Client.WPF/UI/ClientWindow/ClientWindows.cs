using System.Windows;
using SRS.Client.Core;
using SRS.Client.Desktop;
using SRS.Client.ViewModels;
using SRS.Client.WPF.UI.ClientWindow.AWACSRadioOverlayWindow;
using SRS.Client.WPF.UI.ClientWindow.ClientList;
using SRS.Client.WPF.Utils;

namespace SRS.Client.WPF.UI.ClientWindow;

/// <summary>The other windows of this client.</summary>
public sealed class ClientWindows(Window owner, ClientSession session, IDialogs dialogs)
    : OpenWindows<Window>(AppSettings.In(session.Settings))
{
    public override void UseDarkTheme(bool dark)
    {
        ThemeHelper.ApplyTheme(dark);
    }

    protected override Window NewRadioOverlay()
    {
        return new RadioOverlayWindow.RadioOverlayWindow(session, dialogs);
    }

    protected override Window NewAWACSOverlay()
    {
        return new AwaRadioOverlayWindow(session, dialogs);
    }

    protected override Window NewServerSettings()
    {
        return new ServerSettingsWindow.ServerSettingsWindow(session);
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
        window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        window.Owner = owner;
        window.Show();
    }
}
