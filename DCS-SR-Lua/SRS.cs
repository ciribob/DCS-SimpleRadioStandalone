using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Microsoft.Win32;
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace Ciribob.DCS.SimpleRadio.Standalone.Lua
{
    /// <summary>
    /// Starts the SRS client from a GameGUI hook. On failure the functions return an empty or false value and a message.
    /// They must never raise a Lua error: that longjmps over managed frames, and out of a catch it leaves .NET a pointer
    /// to an exception that is gone. DCS then crashes at a later exception or garbage collection.
    /// </summary>
    public sealed class SRS
    {
        private static readonly NLog.Logger Logger = NLog.LogManager.GetCurrentClassLogger();
        SRS()
        {
            // Log with the SRS client's NLog.config. This runs inside DCS, so a missing or broken config (or
            // registry key) must never throw: without one, logging is simply off and the library still works.
            try
            {
                var config = Path.Combine([GetSRSPath(), "Client", "NLog.config"]);
                if (File.Exists(config))
                    NLog.LogManager.Configuration = new NLog.Config.XmlLoggingConfiguration(config);
            }
            catch (Exception)
            {
                // no logging
            }

            Logger.Info("SRS Lua Library loaded.");
        }

        public static readonly SRS Instance = new();

        static Native.Register[] registry = [
            State.CreateRegister("start_srs", Start_SRS),
            State.CreateRegister("get_srs_path", Get_SRS_Path),
            new()
        ];

        [UnmanagedCallersOnly(EntryPoint = "luaopen_srs")]
        public static int LuaOpen(IntPtr stateIn)
        {
            var lua = new State(stateIn);
            try
            {
                Logger.Trace("SRS LuaOpen for state {stateIn}", stateIn);
                lua.Register("srs", registry);

                // loaded by DCS, so there's no .NET entry assembly to take the version from: use ours
                UpdaterChecker.SetHostVersion(typeof(SRS).Assembly);

                // push constants.
                lua.Push(UpdaterChecker.VERSION);
                lua.SetField(-2, "VERSION");
            }
            catch (Exception e)
            {
                // require() returns this false, which the hook takes as "not loaded"
                Logger.Error(e, "Error in open");
                lua.Push(false);
            }
            return 1;
        }

        static string GetSRSPath()
        {
            var value = Registry.GetValue(@"HKEY_CURRENT_USER\SOFTWARE\DCS-SR-Standalone", "SRPathStandalone", "")?.ToString();
            if (string.IsNullOrEmpty(value))
            {
                throw new Exception("the SRS folder isn't in the registry. Run the SRS installer, or \"Set SRS Path\" in the client");
            }

            return value;
        }

        /// <summary>start_srs(host) -> true if it was started, or false and, unless SRS was already running, the reason</summary>
        static int Start_SRS(IntPtr state)
        {
            var lua = new State(state);
            try
            {
                var host = lua.ToString(1);
                Logger.Trace("start_srs({host})", host);
                if (IsRunning())
                {
                    Logger.Debug("SRS already running.");
                    lua.Push(false);
                    return 1;
                }


                var path = Path.Combine([GetSRSPath(), "Client"]);
                Logger.Info("Launching SRS at {path}", path);
                // Through the shell, or Windows refuses when SR-ClientRadio.exe is set to run as administrator
                using var proc = Process.Start(new ProcessStartInfo
                {
                    WorkingDirectory = path,
                    FileName = Path.Combine([path, "SR-ClientRadio.exe"]),
                    Arguments = $"-host={host}",
                    UseShellExecute = true
                });

                lua.Push(true);
            }
            catch (Exception e)
            {
                Logger.Error(e, "start_srs");
                lua.Push(false);
                lua.Push(e.Message);
                return 2;
            }

            return 1;
        }

        static bool IsRunning()
        {
            var instances = Process.GetProcessesByName("sr-clientradio");
            // Immediately dispose or we leak
            // https://github.com/mono/mono/issues/10143
            foreach (var instance in instances)
            {
                instance.Dispose();
            }
            return instances.Length > 0;
        }

        /// <summary>get_srs_path() -> the folder, or "" and the reason</summary>
        static int Get_SRS_Path(IntPtr state)
        {
            var lua = new State(state);
            try
            {
                Logger.Trace("get_srs_path()");
                var srsPath = GetSRSPath();
                Logger.Trace(srsPath);
                lua.Push(srsPath);
            }
            catch (Exception e)
            {
                Logger.Error(e, "get_srs_path");
                lua.Push("");
                lua.Push(e.Message);
                return 2;
            }

            return 1;
        }
    }
}
