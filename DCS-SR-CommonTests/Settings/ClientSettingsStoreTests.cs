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
    public void CorruptProfileFileIsBackedUpNextToIt() // was known bug #25
    {
        const string corrupt = "[Client Settings\nRadioEncryptionEffects = \"broken";
        File.WriteAllText(Path.Combine(_dir, "global.cfg"), Golden.ReadText("existing_global.cfg"));
        File.WriteAllText(Path.Combine(_dir, "Hornet.cfg"), corrupt);

        NewStore();

        Assert.AreEqual(corrupt, Read("Hornet.cfg.bak"));
        Assert.AreEqual("", Read("Hornet.cfg").Trim());
    }

    [TestMethod]
    public void ProfileNamedGlobalLeavesTheGlobalSettingsAlone() // was known bug #26
    {
        var store = NewStore();
        store.ProfileSettingsStore.AddNewProfile("global");
        store.ProfileSettingsStore.CurrentProfileName = "global";
        store.ProfileSettingsStore.SetClientSettingBool(ProfileSettingsKeys.RadioEncryptionEffects, false);

        StringAssert.Contains(Read("global.cfg"), "SettingsProfiles");
        StringAssert.Contains(Read("global_profile.cfg"), "RadioEncryptionEffects");

        store.ProfileSettingsStore.RemoveProfile("global");
        Assert.IsTrue(File.Exists(Path.Combine(_dir, "global.cfg")));
        Assert.IsFalse(File.Exists(Path.Combine(_dir, "global_profile.cfg")));
    }

    [TestMethod]
    [DataRow("Hornet", "Hornet")]
    [DataRow("  My Hornet.cfg ", "My Hornet")]
    [DataRow("..\\..\\evil", "....evil")]
    [DataRow("a/b:c", "abc")]
    [DataRow(" Default ", "Default 1")]
    [DataRow("GLOBAL", "GLOBAL 1")]
    [DataRow("nul", "nul 1")]
    [DataRow("???", "")]
    [DataRow(null, "")]
    public void ProfileNamesAreMadeSafe(string typed, string expected)
    {
        Assert.AreEqual(expected, ProfileSettingsStore.CleanProfileName(typed));
    }

    [TestMethod]
    [DataRow("{default.cfg,Hornet.cfg}", "default,Hornet")]
    [DataRow("{Hornet}", "default,Hornet")]
    [DataRow("{Hornet,default,hornet}", "Hornet,default")]
    [DataRow("default.cfg", "default")]
    public void ProfilesAreKeptHoweverTheListIsWritten(string saved, string expected) // was known bug #27
    {
        File.WriteAllText(Path.Combine(_dir, "global.cfg"), $"[Client Settings]\nSettingsProfiles = {saved}\n");
        Assert.AreEqual(expected, string.Join(",", NewStore().ProfileSettingsStore.ProfileNames));
    }

    private ProfileSettingsStore StoreWithHornet()
    {
        var profiles = NewStore().ProfileSettingsStore;
        profiles.AddNewProfile("Hornet");
        profiles.CurrentProfileName = "Hornet";
        profiles.SetClientSettingFloat(ProfileSettingsKeys.NATOToneVolume, 0.7f);
        return profiles;
    }

    private void AssertHasHornetSettings(string name)
    {
        var reloaded = NewStore().ProfileSettingsStore;
        CollectionAssert.AreEquivalent(new[] { "default", name }, reloaded.ProfileNames);
        reloaded.CurrentProfileName = name;
        Assert.AreEqual(0.7f, reloaded.GetClientSettingFloat(ProfileSettingsKeys.NATOToneVolume));
    }

    [TestMethod]
    [DataRow("Viper")]
    [DataRow("HORNET")] // the same file on Windows
    [DataRow("Hornet")]
    public void RenamingAProfileKeepsItsSettings(string newName) // was known bug #35
    {
        StoreWithHornet().RenameProfile("Hornet", newName);
        AssertHasHornetSettings(newName);
    }

    [TestMethod]
    public void AnExistingProfileIsNeverOverwritten() // was known bug #36
    {
        var profiles = StoreWithHornet();
        profiles.AddNewProfile("hornet");
        profiles.CopyProfile("default", "Hornet");
        profiles.RenameProfile("default", "Hornet");
        AssertHasHornetSettings("Hornet");
    }}
