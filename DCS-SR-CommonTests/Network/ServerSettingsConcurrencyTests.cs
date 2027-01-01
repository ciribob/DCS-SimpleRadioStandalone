using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>
///     A setting missing from server.cfg is added the first time it is read, and settings are read from many threads.
/// </summary>
[TestClass]
public class ServerSettingsConcurrencyTests
{
    [TestMethod]
    public void MissingSettingsCanBeAddedWhileOthersAreRead()
    {
        var previousCfg = ServerSettingsStore.CFG_FILE_NAME;
        var dir = Path.Combine(Path.GetTempPath(), "srs-settings-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var keys = Enum.GetValues<ServerSettingsKeys>();

            for (var round = 0; round < 40; round++)
            {
                ServerSettingsStore.CFG_FILE_NAME = Path.Combine(dir, $"server{round}.cfg");
                var store = new ServerSettingsStore();
                using var start = new Barrier(4);
                var adding = true;

                var tasks = Enumerable.Range(0, 3).Select(_ => Task.Factory.StartNew(() =>
                {
                    start.SignalAndWait();
                    while (Volatile.Read(ref adding))
                    {
                        store.ToDictionary();
                        store.GetAllSettings();
                        store.GetGeneralSetting(ServerSettingsKeys.TRANSMISSION_LOG_ENABLED);
                    }
                }, TaskCreationOptions.LongRunning)).ToArray();

                start.SignalAndWait();
                try
                {
                    foreach (var key in keys) store.GetGeneralSetting(key);
                }
                finally
                {
                    Volatile.Write(ref adding, false);
                }

                Task.WaitAll(tasks);
            }
        }
        finally
        {
            ServerSettingsStore.CFG_FILE_NAME = previousCfg;
            try
            {
                Directory.Delete(dir, true);
            }
            catch (IOException)
            {
                // temp folder, the OS cleans it
            }
        }
    }
}
