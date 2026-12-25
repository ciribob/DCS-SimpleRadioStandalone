using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
    private NotifyIcon _notifyIcon;
    private readonly ClientSettingsStore _settings;
    private readonly string _host;
    private bool _loggingReady;
    private readonly bool _needsAdministrator;

    public App()
    {
        System.Windows.Forms.Application.EnableVisualStyles();

        // Common ones to use are -lang:en-us , -lang:zh , -lang:zh-cn , -lang:fr
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        var arguments = StartArguments.Parse(args);
        _host = arguments.Host;

        SentrySdk.Init("https://1b22a96cbcc34ee4b9db85c7fa3fe4e3@o414743.ingest.sentry.io/5304752");
        AppDomain.CurrentDomain.UnhandledException += UnhandledExceptionHandler;

        var location = AppDomain.CurrentDomain.BaseDirectory;

        var dllsToValidate = new[] { "opus.dll", "speexdsp.dll" };
        foreach (var dll in dllsToValidate)
        {
            if (!File.Exists(location + "\\" + dll))
            {
                TaskDialog.ShowDialog(new TaskDialogPage
                {
                    Caption = $"Installation Error!",
                    Heading = $"You are missing the {dll}",
                    Text = $"Reinstall using the Installer and don't move the client from the installation directory!",
                    Icon = TaskDialogIcon.Error,
                    Buttons = { TaskDialogButton.OK }
                });

                Environment.Exit(1);
            }
        }

        ClientLog.Start("clientlog", args);
        _loggingReady = true;
        arguments.UseLanguage();

        // after the log is ready: they report lines they can't use
        _settings = new ClientSettingsStore(arguments.SettingsFolder);
        _appSettings = AppSettings.In(_settings);

#if !DEBUG
            if (!OnlyClient.Claim())
            {
                if (_appSettings.Current.AllowMultipleInstances || arguments.AllowMultiple)
                {
                    Logger.Warn("Another SRS instance is already running, allowing multiple instances due to config setting");
                }
                else
                {
                    Logger.Warn("Another SRS instance is already running, preventing second instance startup");

                    TaskDialog.ShowDialog(new TaskDialogPage
                    {
                        Caption = "Multiple SimpleRadio clients started!",
                        Heading = "Another instance of the SimpleRadio client is already running!",
                        Text = $"This one will now quit. Check your system tray for the SRS Icon",
                        Icon = TaskDialogIcon.Error,
                        Buttons = { TaskDialogButton.OK }
                    });

                    Environment.Exit(0);
                    return;
                }
            }
#endif

        // before anything is opened that the other one needs, such as the ports for DCS
        _needsAdministrator = Administrator.IsMissing(_appSettings.Current.RequireAdmin);
        if (_needsAdministrator && Administrator.TryRestart(args))
        {
            _settings.Dispose();
            LogManager.Shutdown();
            Environment.Exit(0);
        }

        InitNotificationIcon();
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
    protected override void OnStartup(StartupEventArgs e)
    {
        ThemeHelper.ApplyTheme(_appSettings.Current.DarkMode);
        base.OnStartup(e);

        var window = new MainWindow(ClientFactory.Create(_settings), _host);
        if (!_appSettings.Current.StartMinimised) window.Show();
        if (_needsAdministrator)
            _ = TaskDialog.ShowDialogAsync(new TaskDialogPage
            {
                Caption = "UAC Error",
                Heading = "SRS could not restart with elevated privileges.",
                Text = "Unless you have a very specific need you should disable the Require Admin option in the settings.",
                Icon = TaskDialogIcon.Warning,
                Buttons = { TaskDialogButton.OK }
            });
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
