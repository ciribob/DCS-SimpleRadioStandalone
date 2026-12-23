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
using NLog.Config;
using NLog.Targets;
using NLog.Targets.Wrappers;
using Sentry;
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
    private bool _loggingReady;
    private Mutex SingleInstanceMutex { get; set; }

    public App()
    {
#if false
        // Useful to track down threading issues.
        if (!ThreadPool.SetMinThreads(1, 1))
        {
            Debug.Assert(false, "Unable to set min threads!");
        }

        if (!ThreadPool.SetMaxThreads(1, 1))
        {
            Debug.Assert(false, "Unable to set max threads!");
        }
#endif

        System.Windows.Forms.Application.EnableVisualStyles();

        // Common ones to use are -lang:en-us , -lang:zh , -lang:zh-cn , -lang:fr
        try
        {
            string lang = Environment.GetCommandLineArgs().FirstOrDefault(x => x.StartsWith("-lang:"))?.Substring(6);
            if (!string.IsNullOrEmpty(lang))
            {
                Logger.Warn($"Command Line Set Language Code : {lang}");
                Thread.CurrentThread.CurrentUICulture = new CultureInfo(lang);
            }
        } catch (CultureNotFoundException e){ Logger.Error(e.Message); }
        catch { /* ignored */ }


        SentrySdk.Init("https://1b22a96cbcc34ee4b9db85c7fa3fe4e3@o414743.ingest.sentry.io/5304752");
        AppDomain.CurrentDomain.UnhandledException += UnhandledExceptionHandler;

        var location = AppDomain.CurrentDomain.BaseDirectory;
        //var location = Assembly.GetExecutingAssembly().Location;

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

        SetupLogging();

        ListArgs();

        // after the log is ready: they report lines they can't use
        _settings = new ClientSettingsStore(SettingsFolder());
        _appSettings = AppSettings.In(_settings);

#if !DEBUG
            if (IsClientRunning())
            {
                //check environment flag

                var args = Environment.GetCommandLineArgs();
                var allowMultiple = false;

                foreach (var arg in args)
                {
                    if (arg.Contains("-allowMultiple"))
                    {
                        //restart flag to promote to admin
                        allowMultiple = true;
                    }
                }

                if (_appSettings.Current.AllowMultipleInstances || allowMultiple)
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

        RequireAdmin();

        InitNotificationIcon();
    }

    /// <summary>"-cfg=folder" keeps the settings elsewhere than in the current directory.</summary>
    private static string SettingsFolder()
    {
        var folder = "";
        foreach (var arg in Environment.GetCommandLineArgs())
            if (arg.Trim().StartsWith("-cfg="))
                folder = arg.Trim().Replace("-cfg=", "").Trim();

        // "D:" alone would be the current folder of that drive
        return folder.EndsWith(':') ? folder + Path.DirectorySeparatorChar : folder;
    }

    private void ListArgs()
    {
        Logger.Info("Arguments:");
        var args = Environment.GetCommandLineArgs();
        foreach (var s in args) Logger.Info(s);
    }

    private void RequireAdmin()
    {
        var principal = new WindowsPrincipal(WindowsIdentity.GetCurrent());
        var hasAdministrativeRight = principal.IsInRole(WindowsBuiltInRole.Administrator);
        
        Logger.Info($"User running as admin: {hasAdministrativeRight}");
        if (!_appSettings.Current.RequireAdmin)
        {
            Logger.Info("Admin rights not required");
            return;
        }

        if (!hasAdministrativeRight &&
            _appSettings.Current.RequireAdmin)
        {
            Logger.Info($"Attempting to elevate to admin");

            Task.Run(async Task () =>
            {
                var location = AppDomain.CurrentDomain.BaseDirectory;

                var startInfo = new ProcessStartInfo
                {
                    UseShellExecute = true,
                    WorkingDirectory = "\"" + location + "\"",
                    FileName = "SR-ClientRadio.exe",
                    Verb = "runas",
                    Arguments = GetArgsString() + " -allowMultiple"
                };
                try
                {
                    //TODO fix process start
                    var p = Process.Start(startInfo);
                    var dispatcher = Dispatcher;
                    if (dispatcher != null)
                    {
                        //shutdown this process as another has started
                        await Dispatcher.InvokeAsync(async Task () =>
                        {
                            if (_notifyIcon != null)
                                _notifyIcon.Visible = false;

                            Environment.Exit(0);
                        });
                    }
                    
                }
                catch (Win32Exception)
                {
                    await TaskDialog.ShowDialogAsync(new TaskDialogPage
                    {
                        Caption = "UAC Error",
                        Heading = "SRS could not restart with elevated privileges.",
                        Text = $"Unless you have a very specific need you should disable the Require Admin option in the settings.",
                        Icon = TaskDialogIcon.Warning,
                        Buttons = { TaskDialogButton.OK }
                    });
                }
            });
        }
    }

    private string GetArgsString()
    {
        var builder = new StringBuilder();
        var args = Environment.GetCommandLineArgs();
        foreach (var s in args)
        {
            if (builder.Length > 0) builder.Append(" ");

            if (s.Contains("-cfg="))
            {
                var str = s.Replace("-cfg=", "-cfg=\"");

                builder.Append(str);
                builder.Append("\"");
            }
            else if (s.Contains("SR-ClientRadio.exe"))
            {
                ///ignore
            }
            else
            {
                builder.Append(s);
            }
        }

        return builder.ToString();
    }

    private bool IsClientRunning()
    {
        bool created;
        SingleInstanceMutex = new Mutex(true, "DCS-SimpleRadioStandalone", out created);
        return !created;
    }

    /*
     * Changes to the logging configuration in this method must be replicated in
     * this VS project's NLog.config file
     */
    private void SetupLogging()
    {
        // If there is a configuration file then this will already be set
        if (LogManager.Configuration != null)
        {
            _loggingReady = true;
            return;
        }

        var config = new LoggingConfiguration();
        var fileTarget = new FileTarget
        {
            FileName = "clientlog.txt",
            ArchiveFileName = "clientlog.old.txt",
            MaxArchiveFiles = 1,
            ArchiveAboveSize = 104857600,
            Layout =
                @"${longdate} | ${logger} | ${message} ${exception:format=toString,Data:maxInnerExceptionLevel=1}"
        };

        var wrapper = new AsyncTargetWrapper(fileTarget, 5000, AsyncTargetWrapperOverflowAction.Discard);
        config.AddTarget("asyncFileTarget", wrapper);
        config.LoggingRules.Add(new LoggingRule("*", LogLevel.Info, wrapper));

        LogManager.Configuration = config;
        _loggingReady = true;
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
            Icon = SRS.Client.WPF.Properties.Resources.audio_headset,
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

        var window = new MainWindow(ClientFactory.Create(_settings));
        if (!_appSettings.Current.StartMinimised) window.Show();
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
