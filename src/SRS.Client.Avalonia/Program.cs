using System;
using System.Globalization;
using System.IO;
using System.Linq;
using Avalonia;
using NLog;
using NLog.Config;
using NLog.Targets;
using NLog.Targets.Wrappers;

namespace SRS.Client.Avalonia;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        SetupLogging();
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogManager.GetCurrentClassLogger()
            .Error(e.ExceptionObject as Exception, "Received unhandled exception");
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // the designer uses it too
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>().UsePlatformDetect();
    }

    /// <summary>"-cfg=folder" keeps the settings elsewhere than in the current directory.</summary>
    internal static string SettingsFolder(string[] args)
    {
        var folder = args.LastOrDefault(arg => arg.Trim().StartsWith("-cfg=", StringComparison.Ordinal))?.Trim()[5..].Trim() ?? "";

        // "D:" alone would be the current folder of that drive
        return folder.EndsWith(':') ? folder + Path.DirectorySeparatorChar : folder;
    }

    /// <summary>Not in the log of the WPF client: both may run from the same folder.</summary>
    private static void SetupLogging()
    {
        if (LogManager.Configuration != null) return;

        var file = new FileTarget
        {
            FileName = "clientlog-avalonia.txt",
            ArchiveFileName = "clientlog-avalonia.old.txt",
            MaxArchiveFiles = 1,
            ArchiveAboveSize = 104857600,
            Layout = "${longdate} | ${logger} | ${message} ${exception:format=toString,Data:maxInnerExceptionLevel=1}"
        };
        var config = new LoggingConfiguration();
        config.LoggingRules.Add(new LoggingRule("*", LogLevel.Info,
            new AsyncTargetWrapper(file, 5000, AsyncTargetWrapperOverflowAction.Discard)));
        LogManager.Configuration = config;
        LogManager.GetCurrentClassLogger().Info(CultureInfo.InvariantCulture, "Started with Avalonia");
    }
}
