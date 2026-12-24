using System;
using System.IO;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>The settings the server prints when it starts must not have passwords or keys in them.</summary>
[TestClass]
public class SettingsDumpTests
{
    private string _dir;
    private string _previousCfg;

    [TestInitialize]
    public void Setup()
    {
        _previousCfg = ServerSettingsStore.CFG_FILE_NAME;
        _dir = Path.Combine(Path.GetTempPath(), "srs-settings-dump-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        ServerSettingsStore.CFG_FILE_NAME = Path.Combine(_dir, "server.cfg");
    }

    [TestCleanup]
    public void Cleanup()
    {
        ServerSettingsStore.CFG_FILE_NAME = _previousCfg;
        try
        {
            Directory.Delete(_dir, true);
        }
        catch (IOException)
        {
            // temp folder, the OS cleans it
        }
    }

    [TestMethod]
    public void PasswordsAndKeysAreMasked()
    {
        var store = ServerSettingsStore.Instance;
        store.SetExternalAWACSModeSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE_BLUE_PASSWORD, "made-up-blue");
        store.SetExternalAWACSModeSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE_RED_PASSWORD, "made-up-red");
        store.SetServerSetting(ServerSettingsKeys.HTTP_SERVER_API_KEY, "made-up-key");

        var dump = store.GetAllSettings();

        Assert.IsFalse(string.Join("\n", dump).Contains("made-up"));
        CollectionAssert.Contains(dump, "EXTERNAL_AWACS_MODE_BLUE_PASSWORD = ********");
        CollectionAssert.Contains(dump, "EXTERNAL_AWACS_MODE_RED_PASSWORD = ********");
        CollectionAssert.Contains(dump, "HTTP_SERVER_API_KEY = ********");
    }

    [TestMethod]
    public void AnEmptyPasswordIsShownAsEmpty()
    {
        var store = ServerSettingsStore.Instance;
        store.SetExternalAWACSModeSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE_RED_PASSWORD, "");

        CollectionAssert.Contains(store.GetAllSettings(), "EXTERNAL_AWACS_MODE_RED_PASSWORD = ");
    }
}
