using System;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Styling;
using NLog;
using SRS.Client.ViewModels;
using SRS.Settings;

namespace SRS.Client.Avalonia;

public partial class App : Application
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private Mutex? _onlyOne;
    private TrayIcon? _tray;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        // without a lifetime it is a test, which makes the windows itself
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) Start(desktop);
        base.OnFrameworkInitializationCompleted();
    }

    private void Start(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var args = desktop.Args ?? [];
        var settings = new ClientSettingsStore(Program.SettingsFolder(args));
        var app = AppSettings.In(settings).Current;
        UseDarkTheme(app.DarkMode);

        if (!IsOnlyOne() && !app.AllowMultipleInstances && !Array.Exists(args, arg => arg.Contains("-allowMultiple")))
        {
            Logger.Warn("Another SRS instance is already running, preventing second instance startup");
            desktop.MainWindow = new MessageWindow("Multiple SimpleRadio clients started!",
                "Another instance of the SimpleRadio client is already running!",
                "This one will now quit. The WPF and the Avalonia client can't run at the same time either: both would listen to the same game.",
                "OK");
            return;
        }

        // before anything is opened that the other one needs, such as the ports for DCS
        var needsAdministrator = Administrator.IsMissing(app.RequireAdmin);
        if (needsAdministrator && Administrator.TryRestart(args))
        {
            settings.Dispose();
            LogManager.Shutdown();
            Environment.Exit(0);
        }

        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var dialogs = new Dialogs();
        var window = new MainWindow(ClientFactory.Create(settings, dialogs), dialogs, args);
        dialogs.Owner = window;
        window.Closed += (_, _) =>
        {
            settings.Dispose();
            _tray?.Dispose();
            desktop.Shutdown();
        };
        ShowTrayIcon(window);
        if (!app.StartMinimised) window.Show();
        if (needsAdministrator) _ = dialogs.ShowNotAdministratorAsync();
    }

    internal static void UseDarkTheme(bool dark)
    {
        Current!.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
    }

    /// <summary>The WPF client has the same mutex.</summary>
    private bool IsOnlyOne()
    {
        _onlyOne = new Mutex(true, "DCS-SimpleRadioStandalone", out var created);
        return created;
    }

    private void ShowTrayIcon(MainWindow window)
    {
        var show = new NativeMenuItem("Show");
        show.Click += (_, _) => window.ShowAgain();
        var quit = new NativeMenuItem("Quit");
        quit.Click += (_, _) => window.Close();

        _tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://SR-ClientRadio-Avalonia/Assets/audio-headset.ico"))),
            ToolTipText = "DCS-SRS",
            Menu = new NativeMenu { show, quit }
        };
        _tray.Clicked += (_, _) => window.ShowAgain();
    }
}
