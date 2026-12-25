using System;
using Avalonia;
using NLog;
using SRS.Client.Desktop;

namespace SRS.Client.Avalonia;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // not the log of the WPF client: both may run from the same folder
        ClientLog.Start("clientlog-avalonia", args);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => LogManager.GetCurrentClassLogger()
            .Error(e.ExceptionObject as Exception, "Received unhandled exception");
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // the designer uses it too
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<App>().UsePlatformDetect();
    }
}
