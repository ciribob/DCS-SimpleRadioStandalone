using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using NLog;

namespace Installer
{
    /// <summary>A server that was closed for an update, and how it was started, so that it can be started again.</summary>
    internal sealed class ClosedServer
    {
        private const int CommandLineInformation = 60;
        private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
        private readonly string _arguments;
        private readonly string _program;

        /// <param name="process">While it still runs.</param>
        public ClosedServer(Process process)
        {
            _program = process.MainModule!.FileName;
            _arguments = ArgumentsOf(process);
        }

        /// <summary>Not if it would come up with default settings: another port, and no passwords.</summary>
        public void Start()
        {
            var folder = Path.GetDirectoryName(_program)!;
            if (!File.Exists(_program) || _arguments == null || !File.Exists(Path.Combine(folder, SettingsFile(_arguments))))
            {
                Logger.Warn($"Not starting {_program} {_arguments} again: its program or settings aren't in {folder}");
                return;
            }

            Logger.Info($"Starting {_program} {_arguments} again");
            Process.Start(new ProcessStartInfo(_program, _arguments) { WorkingDirectory = folder, UseShellExecute = false });
        }

        internal static string SettingsFile(string arguments)
        {
            var at = arguments.IndexOf("-cfg=", StringComparison.OrdinalIgnoreCase);
            if (at < 0)
            {
                // the command line server also takes -c C:\x.cfg and --cfg C:\x.cfg
                var option = Regex.Match(arguments, """(?:^|\s)(?:-c|--cfg)\s+(?:"([^"]+)"|(\S+))""");
                return option.Success ? option.Groups[1].Value + option.Groups[2].Value : "server.cfg";
            }

            // -cfg=C:\some folder\server.cfg may have quotes around the path, or around all of it
            var quoted = at > 0 && (arguments[at - 1] == '"' || (at > 1 && arguments[at - 1] == '-' && arguments[at - 2] == '"'));
            var value = arguments[(at + "-cfg=".Length)..];
            if (value.StartsWith('"')) (quoted, value) = (true, value[1..]);
            return value.Split(quoted ? '"' : ' ')[0].Trim();
        }

        /// <returns>Null if Windows doesn't tell.</returns>
        private static string ArgumentsOf(Process process)
        {
            _ = NtQueryInformationProcess(process.Handle, CommandLineInformation, IntPtr.Zero, 0, out var size);
            if (size <= 0) return null;

            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                if (NtQueryInformationProcess(process.Handle, CommandLineInformation, buffer, size, out _) != 0) return null;

                var text = Marshal.PtrToStructure<UnicodeString>(buffer);
                return WithoutProgram(Marshal.PtrToStringUni(text.Buffer, text.Length / 2));
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }

        internal static string WithoutProgram(string commandLine)
        {
            commandLine = commandLine.TrimStart();
            var end = commandLine.StartsWith('"') ? commandLine.IndexOf('"', 1) + 1 : commandLine.IndexOf(' ');
            return end <= 0 ? "" : commandLine[end..].Trim();
        }

        [DllImport("ntdll.dll")]
        private static extern int NtQueryInformationProcess(IntPtr process, int kind, IntPtr information, int length,
            out int needed);

        [StructLayout(LayoutKind.Sequential)]
        private struct UnicodeString
        {
            public ushort Length;
            public ushort MaximumLength;
            public IntPtr Buffer;
        }
    }
}
