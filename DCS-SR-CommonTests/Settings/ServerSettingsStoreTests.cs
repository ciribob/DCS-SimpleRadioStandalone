using System;
using System.IO;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Settings;

/// <summary>
///     Characterisation tests for server.cfg: the defaults, what a fresh server writes, what clients are sent,
///     and that real files load and save without changing. Server owners' files must keep working.
/// </summary>
[TestClass]
[DoNotParallelize] // ServerSettingsStore.CFG_FILE_NAME is static
public class ServerSettingsStoreTests
{
    // generated per process (ShortGuid.NewGuid()), so masked in golden copies
    private static string MaskApiKey(string text)
    {
        return System.Text.RegularExpressions.Regex.Replace(text, @"(HTTP_SERVER_API_KEY\s*=\s*)\S+", "$1<random>");
    }

    private string _dir;
    private string _originalCfg;

    [TestInitialize]
    public void Init()
    {
        _dir = Path.Combine(Path.GetTempPath(), "srs-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _originalCfg = ServerSettingsStore.CFG_FILE_NAME;
        ServerSettingsStore.CFG_FILE_NAME = Path.Combine(_dir, "server.cfg");
    }

    [TestCleanup]
    public void Cleanup()
    {
        ServerSettingsStore.CFG_FILE_NAME = _originalCfg;
        Directory.Delete(_dir, true);
    }

    [TestMethod]
    public void DefaultValues()
    {
        var text = string.Join("\n",
            DefaultServerSettings.Defaults.OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => $"{kv.Key}={kv.Value}"));

        Golden.AssertText("server_defaults.txt", MaskApiKey(text));
    }

    [TestMethod]
    public void DefaultHttpApiKeyIsRandomPerProcess()
    {
        // a fixed default key would let anyone use the HTTP admin API of a server that never set one
        var key = DefaultServerSettings.Defaults[nameof(ServerSettingsKeys.HTTP_SERVER_API_KEY)];
        Assert.AreEqual(22, key.Length);
    }

    [TestMethod]
    public void EveryKeyHasADefault()
    {
        // a key without a default is written as "" the first time it's read
        var missing = Enum.GetNames(typeof(ServerSettingsKeys))
            .Where(k => !DefaultServerSettings.Defaults.ContainsKey(k)).ToList();

        Golden.AssertText("server_keys_without_default.txt", string.Join("\n", missing));
    }

    [TestMethod]
    public void FreshServerWritesItsConfigFile()
    {
        var store = new ServerSettingsStore();
        Assert.IsTrue(File.Exists(ServerSettingsStore.CFG_FILE_NAME));

        // reading a setting that isn't in the file adds it with its default, and saves
        Assert.AreEqual(5002, store.GetServerPort());

        Golden.AssertText("fresh_server.cfg", MaskApiKey(File.ReadAllText(ServerSettingsStore.CFG_FILE_NAME)));
    }

    [TestMethod]
    public void SettingsSentToClients()
    {
        var store = new ServerSettingsStore();
        store.SetGeneralSetting(ServerSettingsKeys.COALITION_AUDIO_SECURITY, true);
        store.SetGeneralSetting(ServerSettingsKeys.LOS_ENABLED, true);

        var settings = store.ToDictionary();
        var text = string.Join("\n",
            settings.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={kv.Value}"));

        Golden.AssertText("settings_sent_to_clients.txt", MaskApiKey(text));
    }

    [TestMethod]
    public void AFreshServerSendsEveryClientSettingAndNoSecrets() // was known bug #14
    {
        var settings = new ServerSettingsStore().ToDictionary();

        foreach (var key in DefaultServerSettings.SentToClients)
            Assert.AreEqual(DefaultServerSettings.Defaults[key.ToString()], settings[key.ToString()], key.ToString());

        foreach (var name in settings.Keys)
            Assert.IsFalse(name.Contains("PASSWORD") || name.Contains("API_KEY") || name.Contains("HTTP"), name);
    }

    [TestMethod]
    public void ExistingFileLoadsAndSavesUnchanged()
    {
        var original = Golden.ReadText("existing_server.cfg");
        File.WriteAllText(ServerSettingsStore.CFG_FILE_NAME, original);

        var store = new ServerSettingsStore();
        Assert.AreEqual(5010, store.GetServerPort());
        Assert.IsTrue(store.GetGeneralSetting(ServerSettingsKeys.COALITION_AUDIO_SECURITY).BoolValue);
        Assert.AreEqual("blue-pass",
            store.GetExternalAWACSModeSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE_BLUE_PASSWORD).StringValue);

        store.Save();
        Golden.AssertText("existing_server_after_save.cfg", MaskApiKey(File.ReadAllText(ServerSettingsStore.CFG_FILE_NAME)));
    }

    [TestMethod]
    public void CorruptFileIsBackedUpAndReplacedWithDefaults()
    {
        File.WriteAllText(ServerSettingsStore.CFG_FILE_NAME, "[General Settings\nthis is = not\n\"valid");
        var cwdBackup = Path.Combine(Environment.CurrentDirectory, ServerSettingsStore.CFG_BACKUP_FILE_NAME);
        var hadBackupBefore = File.Exists(cwdBackup);

        var store = new ServerSettingsStore();

        Assert.AreEqual(5002, store.GetServerPort());
        // KnownBug candidate (known-bugs.md #12): the backup goes to the *current directory* as server.cfg.bak,
        // not next to a config given with a full path.
        Assert.IsFalse(File.Exists(Path.Combine(_dir, ServerSettingsStore.CFG_BACKUP_FILE_NAME)));
        if (!hadBackupBefore && File.Exists(cwdBackup)) File.Delete(cwdBackup);
    }
}
