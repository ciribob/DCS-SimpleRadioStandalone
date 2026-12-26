using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace SRS.DCS.Lua;

/// <summary>
///     Starts a program without giving it DCS's open handles. <see cref="System.Diagnostics.Process" /> always does, and the
///     program then keeps the ports of the DCS scripts open, so that they can't use them again in the next mission.
/// </summary>
internal static unsafe partial class Launcher
{
    public static void Start(string program, string arguments, string folder)
    {
        var startup = new StartupInfo { Size = sizeof(StartupInfo) };
        // Windows may write in the command line
        var commandLine = $"\"{program}\" {arguments}\0".ToCharArray();

        ProcessInformation process;
        fixed (char* line = commandLine)
        {
            if (!CreateProcess(program, line, 0, 0, false, 0, 0, folder, &startup, &process)) throw new Win32Exception();
        }

        CloseHandle(process.Thread);
        CloseHandle(process.Process);
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateProcessW", SetLastError = true,
        StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreateProcess(string program, char* commandLine, nint processSecurity, nint threadSecurity,
        [MarshalAs(UnmanagedType.Bool)] bool inheritHandles, uint flags, nint environment, string folder,
        StartupInfo* startup, ProcessInformation* process);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    // STARTUPINFOW
    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        public int Size;
        public nint Reserved, Desktop, Title;
        public int X, Y, Width, Height, WidthInCharacters, HeightInCharacters, FillAttribute, Flags;
        public short ShowWindow, Reserved2Size;
        public nint Reserved2, Input, Output, Error;
    }

    // PROCESS_INFORMATION
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public nint Process, Thread;
        public int ProcessId, ThreadId;
    }
}
