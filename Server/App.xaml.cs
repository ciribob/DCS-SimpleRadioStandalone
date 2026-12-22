using System;
using System.Runtime;
using System.Windows;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server.TransmissionLogging;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Server.UI;
using Ciribob.DCS.SimpleRadio.Standalone.Server.ViewModels;
using NLog;
using NLog.Config;
using NLog.Targets;
using NLog.Targets.Wrappers;
using Sentry;

namespace Ciribob.DCS.SimpleRadio.Standalone.Server;

public partial class App : Application
{
    private static bool _ownLog;
    private ServerViewModel _server;
    private ServerSettingsStore _settings;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        SetupLogging(); // first: the settings report lines they can't use
        _settings = new ServerSettingsStore(SettingsFile(e.Args));
        SetupTransmissionLog(_settings.Current);
        SentrySdk.Init("https://0935ffeb7f9c46e28a420775a7f598f4@o414743.ingest.sentry.io/5315043");
        DispatcherUnhandledException += (_, error) => LogManager.GetCurrentClassLogger()
            .Error(error.Exception, "Received unhandled exception, exiting");
        GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;

        _server = new ServerViewModel(new SRSServer(_settings), _settings, new ServerDialogs(), new GitHubUpdates());
        if (!await _server.StartAsync())
        {
            Shutdown(1);
            return;
        }

        MainWindow = new ServerWindows(_server).Main;
        MainWindow.Show();
        LogManager.GetCurrentClassLogger().Info("DCS-SRS Server Running - " + SRSVersion.Current);

        await _server.CheckForUpdateAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _server?.Close();
        _settings?.Dispose();
        base.OnExit(e);
    }

    private static string SettingsFile(string[] args)
    {
        var path = ServerSettingsStore.DefaultFileName;
        foreach (var arg in args)
            if (arg.StartsWith("-cfg="))
                path = arg.Replace("-cfg=", "").Trim();
            else if (arg.StartsWith("--cfg="))
                path = arg.Replace("--cfg=", "").Trim();

        return path;
    }

    private static void SetupLogging()
    {
        // If there is a configuration file then this will already be set
        if (LogManager.Configuration != null) return;

        var config = new LoggingConfiguration();
        var fileTarget = new FileTarget
        {
            FileName = "serverlog.txt",
            ArchiveFileName = "serverlog.old.txt",
            MaxArchiveFiles = 1,
            ArchiveAboveSize = 104857600,
            Layout =
                @"${longdate} | ${logger} | ${message} ${exception:format=toString,Data:maxInnerExceptionLevel=1}"
        };

        var wrapper = new AsyncTargetWrapper(fileTarget, 5000, AsyncTargetWrapperOverflowAction.Discard);
        config.AddTarget("asyncFileTarget", wrapper);
        config.LoggingRules.Add(new LoggingRule("*", LogLevel.Info, wrapper));

        LogManager.Configuration = config;
        _ownLog = true;
    }

    private static void SetupTransmissionLog(ServerSettings settings)
    {
        // only at launch if it's enabled. Otherwise it is added when somebody turns it on
        if (_ownLog && settings.TransmissionLogEnabled)
            LogManager.Configuration = LoggingHelper.GenerateTransmissionLoggingConfig(LogManager.Configuration,
                settings.TransmissionLogRetention);
    }
}