using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server.TransmissionLogging;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Server.Properties;
using Ciribob.DCS.SimpleRadio.Standalone.Server.UI.ClientAdmin;
using Ciribob.DCS.SimpleRadio.Standalone.Server.UI.MainWindow;
using NLog;
using NLog.Config;
using NLog.Targets;
using NLog.Targets.Wrappers;
using Sentry;
using LogManager = NLog.LogManager;

namespace Ciribob.DCS.SimpleRadio.Standalone.Server;

public class Bootstrapper : BootstrapperBase
{
    private readonly SimpleContainer _simpleContainer = new();
    private bool loggingReady;
    private readonly ServerSettingsStore _settings;

    public Bootstrapper()
    {
#if false
        // Useful to track down threading issues.
        if (!ThreadPool.SetMinThreads(1, 1))
        {
            Debug.Assert(false, "Unable to set min threads!");
        }

        // NOTE: Needs at least two because of OpenNAT. DiscoverDeviceAsync() used in OpenNATAsync() isn't async through and through,
        // and needs at least one spare thread in the pool to be able to run its tasks.
        if (!ThreadPool.SetMaxThreads(2, 1))
        {
            Debug.Assert(false, "Unable to set max threads!");
        }
#endif
        _settings = OpenSettings();
        
        SentrySdk.Init("https://0935ffeb7f9c46e28a420775a7f598f4@o414743.ingest.sentry.io/5315043");

        Initialize();
        SetupLogging();

        GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
    }
    
    private static ServerSettingsStore OpenSettings()
    {
        var path = ServerSettingsStore.DefaultFileName;
        //check commandline
        var args = Environment.GetCommandLineArgs();

        foreach (var arg in args)
            if (arg.StartsWith("-cfg="))
                path = arg.Replace("-cfg=", "").Trim();
            else if (arg.StartsWith("--cfg="))
                path = arg.Replace("--cfg=", "").Trim();

        return new ServerSettingsStore(path);
    }

    private void SetupLogging()
    {
        // If there is a configuration file then this will already be set
        if (LogManager.Configuration != null)
        {
            loggingReady = true;
            return;
        }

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

        // only add transmission logging at launch if its enabled, defer rule and target creation otherwise
        if (_settings.Current.TransmissionLogEnabled)
        {
            config = LoggingHelper.GenerateTransmissionLoggingConfig(config,
                _settings.Current.TransmissionLogRetention);
        }

        LogManager.Configuration = config;
        loggingReady = true;
    }


    protected override void Configure()
    {
        _simpleContainer.Singleton<IWindowManager, WindowManager>();
        _simpleContainer.Singleton<IEventAggregator, EventAggregator>();
        _simpleContainer.Instance(_settings);
        _simpleContainer.Instance(new SRSServer(_settings));

        _simpleContainer.Singleton<MainViewModel>();
        _simpleContainer.Singleton<ClientAdminViewModel>();
    }

    protected override object GetInstance(Type service, string key)
    {
        var instance = _simpleContainer.GetInstance(service, key);
        if (instance != null)
            return instance;

        throw new InvalidOperationException("Could not locate any instances.");
    }

    protected override IEnumerable<object> GetAllInstances(Type service)
    {
        return _simpleContainer.GetAllInstances(service);
    }


    protected override void OnStartup(object sender, StartupEventArgs e)
    {
        IDictionary<string, object> settings = new Dictionary<string, object>
        {
            { "Icon", new BitmapImage(new Uri("pack://application:,,,/SRS-Server;component/server-10.ico")) },
            { "ResizeMode", ResizeMode.CanMinimize }
        };
        try
        {
            _simpleContainer.GetInstance<SRSServer>().Start();
        }
        catch (Exception ex)
        {
            // already logged; most likely the port is in use
            MessageBox.Show($"{ex.Message} ({_settings.Current.Port})", Properties.Resources.TitleServer,
                MessageBoxButton.OK, MessageBoxImage.Error);
            Application.Shutdown(1);
            return;
        }

        DisplayRootViewForAsync<MainViewModel>(settings);

        var updateCheck = Task.Run(async () => await UpdaterChecker.Instance.CheckForUpdateAsync(_settings.Current.CheckForBetaUpdates));
        updateCheck.Wait();
        var result = updateCheck.Result;
        if (result.UpdateAvailable)
        {
            //Thread.CurrentThread.CurrentUICulture = new CultureInfo("zh-CN");
            var choice = MessageBox.Show($"{Properties.Resources.MsgBoxUpdate1} {result.Branch} {Properties.Resources.MsgBoxUpdate2} {result.Branch} {Properties.Resources.MsgBoxUpdate3}\n\n{Properties.Resources.MsgBoxUpdate4}",
                Properties.Resources.MsgBoxUpdateTitle, MessageBoxButton.YesNoCancel, MessageBoxImage.Information);
                
            if (choice == MessageBoxResult.Yes)
            {
                try
                {
                    UpdaterChecker.Instance.LaunchUpdater(result.Beta);
                }
                catch (Exception)
                {
                    MessageBox.Show($"{Properties.Resources.MsgBoxUpdateFailed}",
                        Properties.Resources.MsgBoxUpdateFailedTitle, MessageBoxButton.YesNoCancel, MessageBoxImage.Information);
                
                    Process.Start( new ProcessStartInfo(result.Url)
                        { UseShellExecute = true });
                }
                
            }
            else if (choice == MessageBoxResult.No)
            {
                Process.Start( new ProcessStartInfo(result.Url)
                    { UseShellExecute = true });
                           
            }
        }
    }

    protected override void BuildUp(object instance)
    {
        _simpleContainer.BuildUp(instance);
    }


    protected override void OnExit(object sender, EventArgs e)
    {
        _simpleContainer.GetInstance<SRSServer>().Stop();
        _settings.Dispose();
    }

    protected override void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (loggingReady)
        {
            var logger = LogManager.GetCurrentClassLogger();
            logger.Error(e.Exception, "Received unhandled exception, exiting");
        }

        base.OnUnhandledException(sender, e);
    }
}