using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Forms;
using NLog;
using Sentry;
using SRS.Client.Desktop;
using SRS.Client.ViewModels;
using SRS.Client.WPF.UI.ClientWindow;
using SRS.Client.WPF.Utils;
using SRS.Settings;
using Application = System.Windows.Application;

namespace SRS.Client.WPF;

/// <summary>
///     Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ISettingsStore<AppSettings> _appSettings;
    private readonly string[] _args = Environment.GetCommandLineArgs().Skip(1).ToArray();
    private readonly StartArguments _arguments;
    private readonly bool _loggingReady;
    private readonly ClientSettingsStore _settings;
    private NotifyIcon _notifyIcon;

    // no dialogs in here: while one is open OnStartup would run, before the styles are loaded
    public App()
    {
        System.Windows.Forms.Application.EnableVisualStyles();
        SentrySdk.Init("https://1b22a96cbcc34ee4b9db85c7fa3fe4e3@o414743.ingest.sentry.io/5304752");
        AppDomain.CurrentDomain.UnhandledException += UnhandledExceptionHandler;

        ClientLog.Start("clientlog", _args);
        _loggingReady = true;

        // Common ones to use are -lang:en-us , -lang:zh , -lang:zh-cn , -lang:fr
        _arguments = StartArguments.Parse(_args);
        _arguments.UseLanguage();

        // after the log is ready: they report lines they can't use
        _settings = new ClientSettingsStore(_arguments.SettingsFolder);
        _appSettings = AppSettings.In(_settings);
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        CheckLibraries();
        CheckOnlyClient();

        // before anything is opened that the other one needs, such as the ports for DCS
        var needsAdministrator = Administrator.IsMissing(_appSettings.Current.RequireAdmin);
        if (needsAdministrator && Administrator.TryRestart(_args))
        {
            _settings.Dispose();
            LogManager.Shutdown();
            Environment.Exit(0);
        }

        InitNotificationIcon();
        ThemeHelper.ApplyTheme(_appSettings.Current.DarkMode);

        var window = new MainWindow(ClientFactory.Create(_settings), _arguments.Host);
        if (!_appSettings.Current.StartMinimised) window.Show();
        if (needsAdministrator)
            _ = TaskDialog.ShowDialogAsync(new TaskDialogPage
            {
                Caption = "UAC Error",
                Heading = "SRS could not restart with elevated privileges.",
                Text = "Unless you have a very specific need you should disable the Require Admin option in the settings.",
                Icon = TaskDialogIcon.Warning,
                Buttons = { TaskDialogButton.OK }
            });
    }

    private static void CheckLibraries()
    {
        foreach (var dll in new[] { "opus.dll", "speexdsp.dll" })
        {
            if (File.Exists(Path.Combine(AppContext.BaseDirectory, dll))) continue;

            TaskDialog.ShowDialog(new TaskDialogPage
            {
                Caption = "Installation Error!",
                Heading = $"You are missing the {dll}",
                Text = "Reinstall using the Installer and don't move the client from the installation directory!",
                Icon = TaskDialogIcon.Error,
                Buttons = { TaskDialogButton.OK }
            });
            Environment.Exit(1);
        }
    }

    private void CheckOnlyClient()
    {
#if !DEBUG
        if (OnlyClient.Claim()) return;

        if (_appSettings.Current.AllowMultipleInstances || _arguments.AllowMultiple)
        {
            Logger.Warn("Another SRS instance is already running, allowing multiple instances due to config setting");
            return;
        }

        Logger.Warn("Another SRS instance is already running, preventing second instance startup");
        TaskDialog.ShowDialog(new TaskDialogPage
        {
            Caption = "Multiple SimpleRadio clients started!",
            Heading = "Another instance of the SimpleRadio client is already running!",
            Text = "This one will now quit. Check your system tray for the SRS Icon",
            Icon = TaskDialogIcon.Error,
            Buttons = { TaskDialogButton.OK }
        });
        Environment.Exit(0);
#endif
    }

    private void InitNotificationIcon()
    {
        if (_notifyIcon != null) return;
        var notifyIconContextMenuShow = new ToolStripMenuItem
        {
            Text = "Show"
        };
        notifyIconContextMenuShow.Click += NotifyIcon_Show;

        var notifyIconContextMenuQuit = new ToolStripMenuItem
        {
            Text = "Quit"
        };
        notifyIconContextMenuQuit.Click += NotifyIcon_Quit;

        var notifyIconContextMenu = new ContextMenuStrip();

        notifyIconContextMenu.Items.AddRange(new[] { notifyIconContextMenuShow, notifyIconContextMenuQuit });

        _notifyIcon = new NotifyIcon
        {
            Icon = new System.Drawing.Icon(GetResourceStream(new Uri(
                "pack://application:,,,/SR-ClientRadio;component/audio-headset.ico")).Stream),
            Visible = true
        };

        _notifyIcon.ContextMenuStrip = notifyIconContextMenu;
        _notifyIcon.DoubleClick += NotifyIcon_Show;
    }

    private void NotifyIcon_Show(object sender, EventArgs args)
    {
        MainWindow?.Show();
        MainWindow.WindowState = WindowState.Normal;
    }

    private void NotifyIcon_Quit(object sender, EventArgs args)
    {
        MainWindow?.Close();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_notifyIcon != null)
            _notifyIcon.Visible = false;
        base.OnExit(e);
    }

    private void UnhandledExceptionHandler(object sender, UnhandledExceptionEventArgs e)
    {
        if (_loggingReady)
        {
            var logger = LogManager.GetCurrentClassLogger();
            logger.Error((Exception)e.ExceptionObject, "Received unhandled exception, {0}",
                e.IsTerminating ? "exiting" : "continuing");
        }
    }
}
