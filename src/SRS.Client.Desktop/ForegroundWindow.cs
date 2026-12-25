using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SRS.Client.Desktop;

/// <summary>The window of Windows that has the keyboard.</summary>
[SupportedOSPlatform("windows")]
public static class ForegroundWindow
{
    private const int Restore = 9;

    [DllImport("User32.dll", EntryPoint = "GetForegroundWindow")]
    public static extern nint Get();

    /// <summary>Also out of the taskbar.</summary>
    public static void Set(Process process)
    {
        var window = process.MainWindowHandle;
        if (IsIconic(window)) ShowWindow(window, Restore);

        SetForegroundWindow(window);
    }

    [DllImport("User32.dll")]
    private static extern bool SetForegroundWindow(nint window);

    [DllImport("User32.dll")]
    private static extern bool ShowWindow(nint window, int command);

    [DllImport("User32.dll")]
    private static extern bool IsIconic(nint window);
}
