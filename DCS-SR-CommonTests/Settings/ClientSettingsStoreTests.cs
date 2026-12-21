using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Settings;

/// <summary>
///     Characterisation tests for the client's global.cfg and per-profile .cfg files. Players' existing files
///     must keep loading with the same meaning after the settings redesign.
///     GlobalSettingsStore is a singleton with a private constructor and a static Path, so each test builds a
///     fresh instance by reflection against its own temp folder.
/// </summary>
[TestClass]
[DoNotParallelize] // GlobalSettingsStore.Path is static
public class ClientSettingsStoreTests
{
    private string _dir;
    private string _originalPath;

    [TestInitialize]
    public void Init()
    {
        _dir = Path.Combine(Path.GetTempPath(), "srs-client-tests-" + Guid.NewGuid().ToString("N")) +
               Path.DirectorySeparatorChar;
        Directory.CreateDirectory(_dir);
        _originalPath = GlobalSettingsStore.Path;
        GlobalSettingsStore.Path = _dir;
    }

    [TestCleanup]
    public void Cleanup()
    {
        GlobalSettingsStore.Path = _originalPath;
        Directory.Delete(_dir, true);
    }

    private static GlobalSettingsStore NewStore()
    {
        return (GlobalSettingsStore)Activator.CreateInstance(typeof(GlobalSettingsStore), true);
    }

    private static string Sorted(IEnumerable<KeyValuePair<string, string>> settings)
    {
        return string.Join("\n",
            settings.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={kv.Value}"));
    }

    private string Read(string file)
    {
        return File.ReadAllText(Path.Combine(_dir, file));
    }

    [TestMethod]
    public void GlobalDefaults()
    {
        var defaults = (Dictionary<string, string>)typeof(GlobalSettingsStore)
            .GetField("defaultGlobalSettings", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(NewStore());
        // ClientIdLong is a new GUID per install
        defaults = defaults.ToDictionary(kv => kv.Key, kv => kv.Key == "ClientIdLong" ? "<random guid>" : kv.Value);
        Golden.AssertText("client_global_defaults.txt", Sorted(defaults));
    }

    [TestMethod]
    public void ProfileDefaults()
    {
        Golden.AssertText("client_profile_defaults.txt", Sorted(ProfileSettingsStore.DefaultSettingsProfileSettings));
    }

    [TestMethod]
    public void FreshInstallWritesGlobalAndDefaultProfile()
    {
        NewStore();

        Golden.AssertText("fresh_global.cfg", Read("global.cfg"));
        Assert.IsTrue(File.Exists(Path.Combine(_dir, "default.cfg")), "default profile file");
        Golden.AssertText("fresh_default_profile.cfg", Read("default.cfg"));
    }

    [TestMethod]
    public void ExistingFilesLoadAndSaveUnchanged()
    {
        File.WriteAllText(Path.Combine(_dir, "global.cfg"), Golden.ReadText("existing_global.cfg"));
        File.WriteAllText(Path.Combine(_dir, "default.cfg"), Golden.ReadText("existing_default_profile.cfg"));
        File.WriteAllText(Path.Combine(_dir, "Hornet.cfg"), Golden.ReadText("existing_hornet_profile.cfg"));

        var store = NewStore();

        Assert.AreEqual("-=JTF=- Viper", store.GetClientSetting(GlobalSettingsKeys.LastSeenName).RawValue);
        CollectionAssert.AreEquivalent(new[] { "default", "Hornet" }, store.ProfileSettingsStore.ProfileNames);
        store.ProfileSettingsStore.CurrentProfileName = "Hornet";
        Assert.IsTrue(store.ProfileSettingsStore.GetClientSettingBool(ProfileSettingsKeys.RadioEncryptionEffects) == false);

        // writing any setting saves the whole file
        store.SetClientSetting(GlobalSettingsKeys.LastSeenName, "-=JTF=- Viper", true);
        Golden.AssertText("existing_global_after_save.cfg", Read("global.cfg"));
        Golden.AssertText("existing_hornet_profile_after_load.cfg", Read("Hornet.cfg"));
    }

    [TestMethod]
    public void CorruptGlobalFileIsBackedUpNextToIt()
    {
        File.WriteAllText(Path.Combine(_dir, "global.cfg"), "[Client Settings\nbroken = \"x");

        NewStore();

        Assert.IsTrue(File.Exists(Path.Combine(_dir, "global.cfg.bak")));
        Golden.AssertText("fresh_global.cfg", Read("global.cfg"));
    }

    [TestMethod]
    [TestCategory("KnownBug")] // known-bugs.md #25
    public void CorruptProfileFileIsReplacedWithoutBackup()
    {
        File.WriteAllText(Path.Combine(_dir, "global.cfg"), Golden.ReadText("existing_global.cfg"));
        File.WriteAllText(Path.Combine(_dir, "Hornet.cfg"), "[Client Settings\nRadioEncryptionEffects = \"broken");

        NewStore();

        // the player's keybinds and settings for this profile are gone, and nothing was kept
        Assert.AreEqual("", Read("Hornet.cfg").Trim());
        Assert.IsFalse(Directory.GetFiles(_dir, "Hornet.cfg*").Any(f => f.EndsWith(".bak")));
    }

    [TestMethod]
    [TestCategory("KnownBug")] // known-bugs.md #26
    public void ProfileNamedGlobalSharesTheGlobalSettingsFile()
    {
        var store = NewStore();
        store.ProfileSettingsStore.AddNewProfile("global");
        store.ProfileSettingsStore.CurrentProfileName = "global";
        store.ProfileSettingsStore.SetClientSettingBool(ProfileSettingsKeys.RadioEncryptionEffects, false);

        // profile files are named <profile>.cfg next to global.cfg, so this profile overwrote global.cfg
        StringAssert.DoesNotMatch(Read("global.cfg"), new System.Text.RegularExpressions.Regex("SettingsProfiles"),
            "KnownBug #26: global.cfg replaced by the profile's contents");
    }
}
