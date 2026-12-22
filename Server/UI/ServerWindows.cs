using System;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Server.UI.ClientAdmin;
using Ciribob.DCS.SimpleRadio.Standalone.Server.UI.MainWindow;
using Ciribob.DCS.SimpleRadio.Standalone.Server.ViewModels;

namespace Ciribob.DCS.SimpleRadio.Standalone.Server.UI;

/// <summary>The main window, and the list of clients that it opens.</summary>
public sealed class ServerWindows
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromMilliseconds(200);
    private readonly ServerViewModel _server;
    private Window _clients;

    public ServerWindows(ServerViewModel server)
    {
        _server = server;
        var view = new MainView { DataContext = server };
        view.ClientsWanted += ShowClients;
        Main = Create($"{Properties.Resources.TitleServer} - {SRSVersion.Current} - {server.Port}", view,
            server.Refresh);
        Main.WindowStartupLocation = WindowStartupLocation.CenterScreen;
    }

    public Window Main { get; }

    /// <summary>Null while it is closed.</summary>
    public Window Clients => _clients;

    public void ShowClients()
    {
        if (_clients != null)
        {
            if (_clients.WindowState == WindowState.Minimized) _clients.WindowState = WindowState.Normal;
            _clients.Activate();
            return;
        }

        _server.Clients.Refresh();
        _clients = Create("SR Client List", new ClientAdminView { DataContext = _server.Clients },
            _server.Clients.Refresh);
        _clients.Owner = Main;
        _clients.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _clients.Closed += (_, _) => _clients = null;
        _clients.Show();
    }

    private static Window Create(string title, FrameworkElement view, Action refresh)
    {
        var window = new Window
        {
            Title = title,
            Content = view,
            Icon = new BitmapImage(new Uri("pack://application:,,,/SRS-Server;component/server-10.ico")),
            ResizeMode = ResizeMode.CanMinimize,
            SizeToContent = SizeToContent.WidthAndHeight
        };
        var timer = new DispatcherTimer { Interval = RefreshInterval };
        timer.Tick += (_, _) => refresh();
        timer.Start();
        window.Closed += (_, _) => timer.Stop();
        return window;
    }
}