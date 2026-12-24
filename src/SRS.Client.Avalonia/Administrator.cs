using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using NLog;

namespace SRS.Client.Avalonia;

/// <summary>Starts this program again as administrator, for users who asked for it in the settings. Only on Windows.</summary>
public static class Administrator
{
    private const string AllowMultiple = "-allowMultiple";
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public static bool IsMissing(bool required)
    {
        if (!OperatingSystem.IsWindows()) return false;

        Logger.Info($"User running as admin: {Environment.IsPrivilegedProcess}, required: {required}");
        return required && !Environment.IsPrivilegedProcess;
    }

    /// <summary>Windows asks the user first, and this waits for the answer.</summary>
    /// <returns>Whether the other one has started, so this one has to quit.</returns>
    public static bool TryRestart(string[] args)
    {
        try
        {
            using var _ = Process.Start(StartInfo(Environment.ProcessPath!, args));
            return true;
        }
        catch (Win32Exception ex)
        {
            Logger.Warn(ex, "Could not restart as administrator");
            return false;
        }
    }

    public static ProcessStartInfo StartInfo(string program, string[] args)
    {
        var info = new ProcessStartInfo(program)
        {
            UseShellExecute = true,
            Verb = "runas",
            // without -cfg= the settings are here
            WorkingDirectory = Environment.CurrentDirectory
        };

        // "dotnet SR-ClientRadio-Avalonia.dll"
        if (Path.GetFileNameWithoutExtension(program).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);

        // this one is still running when the other one looks for it
        foreach (var arg in args.Where(arg => arg != AllowMultiple).Append(AllowMultiple)) info.ArgumentList.Add(arg);
        return info;
    }
}
