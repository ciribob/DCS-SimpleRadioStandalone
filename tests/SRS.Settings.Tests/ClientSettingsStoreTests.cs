using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Adapters.DCS;
using SRS.Client.ViewModels;
using SRS.Settings;
using SRS.Settings.Files;
using SRS.Settings.Input;
using SRS.Tests.Support;

namespace SRS.Settings.Tests;

/// <summary>
///     The client's global.cfg and profile files. Files written by older versions must keep their meaning.
/// </summary>
[TestClass]
public class ClientSettingsStoreTests
{
    private readonly List<ClientSettingsStore> _stores = new();
    private string _dir;

    [TestInitialize]
    public void Init()
    {
        _dir = Path.Combine(Path.GetTempPath(), "srs-client-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    [TestCleanup]
    public void Cleanup()
    {
        foreach (var store in _stores) store.Dispose();
        Directory.Delete(_dir, true);
    }

    private ClientSettingsStore NewStore()
    {
        // saves the changes made so far, as closing the client does
        foreach (var store in _stores) store.Dispose();
        _stores.Add(new ClientSettingsStore(_dir));
        AppSettings.In(_stores[^1]);
        DCSSettings.In(_stores[^1]); // like the client with its windows and games
        _stores[^1].Flush();
        return _stores[^1];
    }

    private static string Defaults<T>(SettingsMap<T> map, T settings) where T : class
    {
        return string.Join("\n", map.ToDictionary(settings)
            .OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={kv.Value}"));
    }

    private void Write(string file, string text)
    {
        File.WriteAllText(Path.Combine(_dir, file), text);
    }

    private string Read(string file)
    {
        return File.ReadAllText(Path.Combine(_dir, file));
    }

    [TestMethod]
    public void GlobalDefaults()
    {
        Golden.AssertText("client_global_defaults.txt", string.Join("\n", new[]
            {
                Defaults(ClientSettings.Map, new ClientSettings()), Defaults(AppSettings.Map, new AppSettings()),
                Defaults(DCSSettings.Map, new DCSSettings())
            }.SelectMany(lines => lines.Split('\n')).Order(StringComparer.Ordinal)));
    }

    [TestMethod]
    public void ProfileDefaults()
    {
        Golden.AssertText("client_profile_defaults.txt", Defaults(ProfileSettings.Map, new ProfileSettings()));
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
    public void ExistingFilesKeepTheirMeaning()
    {
        Write("global.cfg", Golden.ReadText("existing_global.cfg"));
        Write("default.cfg", Golden.ReadText("existing_default_profile.cfg"));
        Write("Hornet.cfg", Golden.ReadText("existing_hornet_profile.cfg"));

        var store = NewStore();

        Assert.AreEqual("-=JTF=- Viper", store.Current.LastSeenName);
        Assert.AreEqual(120, AppSettings.In(store).Current.ClientX);
        CollectionAssert.AreEqual(new[] { "default", "Hornet" }, store.Profiles.Names.ToArray());
        Assert.IsTrue(store.Profiles.Current.RadioEncryptionEffects);

        store.Profiles.Select("Hornet");
        Assert.IsFalse(store.Profiles.Current.RadioEncryptionEffects);
        Assert.AreEqual(0.6f, store.Profiles.Current.NatoToneVolume);
        var ptt = store.Profiles.Bindings[InputBinding.Switch1];
        Assert.AreEqual("Joystick - HOTAS Warthog", ptt.DeviceName);
        Assert.AreEqual((3, -1), (ptt.Button, ptt.ButtonValue));

        Golden.AssertText("existing_global_after_save.cfg", Read("global.cfg"));
        Golden.AssertText("existing_hornet_profile_after_load.cfg", Read("Hornet.cfg"));
        Assert.AreEqual(Golden.ReadText("existing_hornet_profile.cfg"), Read("Hornet.cfg.old-format.bak"));
    }

    [TestMethod]
    public void AFileThatCantBeReadIsKept() // was known bug #25
    {
        const string corrupt = "[Client Settings\nRadioEncryptionEffects = \"broken";
        Write("global.cfg", "[Client Settings]\nSettingsProfiles={default,Hornet}\nwhat is this\nDarkMode=true\n");
        Write("Hornet.cfg", corrupt);

        var store = NewStore();

        // the lines that can be read still count
        Assert.IsTrue(AppSettings.In(store).Current.DarkMode);
        StringAssert.Contains(Read("global.cfg.bak"), "what is this");
        Assert.IsTrue(store.Profiles.Exists("Hornet"));
        Assert.AreEqual(corrupt, Read("Hornet.cfg.bak"));
    }

    [TestMethod]
    public void ProfileNamedGlobalLeavesTheGlobalSettingsAlone() // was known bug #26
    {
        var store = NewStore();
        store.Profiles.Add("global");
        store.Profiles.Select("global");
        store.Profiles.Update(s => s with { RadioEncryptionEffects = false });
        store = NewStore();

        StringAssert.Contains(Read("global.cfg"), "SettingsProfiles");
        StringAssert.Contains(Read("global_profile.cfg"), "RadioEncryptionEffects=false");

        store.Profiles.Remove("global");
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
        Assert.AreEqual(expected, ProfileStore.CleanName(typed));
    }

    [TestMethod]
    [DataRow("{default.cfg,Hornet.cfg}", "default,Hornet")]
    [DataRow("{Hornet}", "default,Hornet")]
    [DataRow("{Hornet,default,hornet}", "Hornet,default")]
    [DataRow("default.cfg", "default")]
    public void ProfilesAreKeptHoweverTheListIsWritten(string saved, string expected) // was known bug #27
    {
        Write("global.cfg", $"[Client Settings]\nSettingsProfiles = {saved}\n");
        Assert.AreEqual(expected, string.Join(",", NewStore().Profiles.Names));
    }

    private ProfileStore StoreWithHornet()
    {
        var profiles = NewStore().Profiles;
        profiles.Add("Hornet");
        profiles.Select("Hornet");
        profiles.Update(s => s with { NatoToneVolume = 0.7f });
        return profiles;
    }

    private void AssertHasHornetSettings(string name)
    {
        var reloaded = NewStore().Profiles;
        CollectionAssert.AreEquivalent(new[] { "default", name }, reloaded.Names.ToArray());
        reloaded.Select(name);
        Assert.AreEqual(0.7f, reloaded.Current.NatoToneVolume);
    }

    [TestMethod]
    [DataRow("Viper")]
    [DataRow("HORNET")] // the same file on Windows
    [DataRow("Hornet")]
    public void RenamingAProfileKeepsItsSettings(string newName) // was known bug #35
    {
        var profiles = StoreWithHornet();
        profiles.Rename("Hornet", newName);
        profiles.Select(newName);
        Assert.AreEqual(0.7f, profiles.Current.NatoToneVolume);
        AssertHasHornetSettings(newName);
    }

    [TestMethod]
    public void AnExistingProfileIsNeverOverwritten() // was known bug #36
    {
        var profiles = StoreWithHornet();
        profiles.Add("hornet");
        profiles.Copy("default", "Hornet");
        profiles.Rename("default", "Hornet");
        AssertHasHornetSettings("Hornet");
    }

    [TestMethod]
    public void ACopyThatFailsChangesNothing() // was known bug #212
    {
        var profiles = StoreWithHornet();
        Directory.CreateDirectory(Path.Combine(_dir, "Viper.cfg")); // so there can't be a file
        Assert.IsFalse(profiles.Copy("Hornet", "Viper"));
        CollectionAssert.AreEqual(new[] { "default", "Hornet" }, profiles.Names.ToList());
        AssertHasHornetSettings("Hornet");
    }

    [TestMethod]
    public void AProfileWhoseFileCannotBeReadIsNotAdded() // was known bug #240
    {
        var profiles = StoreWithHornet();
        using (File.Open(Path.Combine(_dir, "Viper.cfg"), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            Assert.IsFalse(profiles.Add("Viper"));
        CollectionAssert.AreEqual(new[] { "default", "Hornet" }, profiles.Names.ToList());

        Assert.IsTrue(profiles.Add("Viper"), "once it is free");
    }

    [TestMethod]
    public void ACopyHasTheSameSettingsAndItsOwnFile()
    {
        var profiles = StoreWithHornet();
        profiles.SetBinding(Stick(InputBinding.Ptt));
        profiles.Copy("Hornet", "Viper");
        profiles.Select("Hornet");
        profiles.Update(s => s with { NatoToneVolume = 0.1f });

        profiles.Select("Viper");
        Assert.AreEqual(0.7f, profiles.Current.NatoToneVolume);
        Assert.AreEqual("Stick", profiles.Bindings[InputBinding.Ptt].DeviceName);
    }

    [TestMethod]
    public void TheDefaultProfileCantBeRemoved()
    {
        var profiles = StoreWithHornet();
        profiles.Remove("default");
        profiles.Remove("Hornet");
        CollectionAssert.AreEqual(new[] { "default" }, profiles.Names.ToArray());
        Assert.AreEqual("default", profiles.SelectedName);
        Assert.IsFalse(File.Exists(Path.Combine(_dir, "Hornet.cfg")));
    }

    private static InputDevice Stick(InputBinding binding)
    {
        return new InputDevice
        {
            InputBind = binding, DeviceName = "Stick\0", Button = 130, ButtonValue = 4500, InstanceGuid = Guid.NewGuid()
        };
    }

    [TestMethod]
    public void BindingsAreSavedInTheProfile()
    {
        var saved = Stick(InputBinding.Switch1);
        var profiles = StoreWithHornet();
        profiles.SetBinding(saved);
        profiles.SetBinding(Stick(InputBinding.Ptt));
        profiles.RemoveBinding(InputBinding.Ptt);

        profiles = NewStore().Profiles;
        Assert.AreEqual(0, profiles.Bindings.Count);
        profiles.Select("Hornet");
        var loaded = profiles.Bindings.Single().Value;
        Assert.IsTrue(loaded.IsSameBind(saved));
        Assert.AreEqual((InputBinding.Switch1, "Stick"), (loaded.InputBind, loaded.DeviceName));
    }

    [TestMethod]
    public void SelectingAProfileRaisesChanged()
    {
        var profiles = StoreWithHornet();
        var changes = new List<(float, float)>();
        profiles.Changed += (old, now) => changes.Add((old.NatoToneVolume, now.NatoToneVolume));

        profiles.Select("default");
        profiles.Select("default");
        profiles.Update(s => s with { NatoToneVolume = 1 });
        profiles.Select("gone"); // selects the default

        CollectionAssert.AreEqual(new[] { (0.7f, 1.2f), (1.2f, 1f) }, changes);
    }

    [TestMethod]
    [DataRow("{x}")] // was known bug #17
    [DataRow("\"Quoted\" Pilot")] // was known bug #18
    [DataRow("-=JTF=- Viper #1; {a,b}")]
    [DataRow("飞行员")]
    public void AnyTextSurvives(string text)
    {
        var device = Stick(InputBinding.Ptt);
        device.DeviceName = text;
        var store = NewStore();
        store.Update(s => s with { LastSeenName = text, AudioInputDeviceId = text });
        store.Profiles.Add(ProfileStore.CleanName(text)); // was known bug #19
        store.Profiles.SetBinding(device);

        store = NewStore();
        Assert.AreEqual(text, store.Current.LastSeenName);
        Assert.AreEqual(text, store.Current.AudioInputDeviceId);
        Assert.IsTrue(store.Profiles.Exists(ProfileStore.CleanName(text)));
        Assert.AreEqual(text, store.Profiles.Bindings[InputBinding.Ptt].DeviceName);
    }

    [TestMethod]
    public void EachRadioHasItsOwnBalance()
    {
        var profiles = NewStore().Profiles;
        profiles.Update(s => s.WithBalance(0, -1).WithBalance(10, 0.5f));

        var settings = NewStore().Profiles.Current;
        CollectionAssert.AreEqual(new[] { -1f, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0.5f, 0 },
            Enumerable.Range(0, 12).Select(settings.Balance).ToArray());
        StringAssert.Contains(Read("default.cfg"), "IntercomChannel=-1");
        StringAssert.Contains(Read("default.cfg"), "Radio10Channel=0.5");
    }

    [TestMethod]
    public void ABadValueOnlyResetsThatSetting()
    {
        Write("global.cfg",
            "[Client Settings]\nVOXMinimumTime=long\nDarkMode=true\n[Network Settings]\nDCSIncomingUDP=99999\n");
        var store = NewStore();
        Assert.AreEqual((300, true, 9084),
            (store.Current.VOXMinimumTime, AppSettings.In(store).Current.DarkMode, DCSSettings.In(store).Current.DCSIncomingPort));
    }

    [TestMethod]
    [DataRow("1", 0f)] // the default until 2.5.0.1
    [DataRow("2", 6.0206f)]
    [DataRow("0", -60f)]
    [DataRow("0.0001", -60f)]
    [DataRow("1000", 20f)]
    [DataRow("loud", 0f)]
    public void TheCockpitVolumeOfOlderVersionsIsConverted(string saved, float expected)
    {
        Write("default.cfg", $"[Client Settings]\nAmbientCockpitNoiseEffectVolume={saved}\n");
        using (var store = NewStore()) Assert.AreEqual(expected, store.Profiles.Current.AmbientCockpitNoiseGainDb, 0.001f);
        Assert.DoesNotContain("AmbientCockpitNoiseEffectVolume", Read("default.cfg"));

        // an older version that is used again adds the old value, which mustn't replace the new one
        using (var store = NewStore()) store.Profiles.Update(s => s with { AmbientCockpitNoiseGainDb = -12 });
        Write("default.cfg", Read("default.cfg") + "AmbientCockpitNoiseEffectVolume=1\n");
        using (var store = NewStore()) Assert.AreEqual(-12f, store.Profiles.Current.AmbientCockpitNoiseGainDb);
    }

    [TestMethod]
    [DataRow("14000", -8)] // the default until 2.5.0.0
    [DataRow("20000", -5)]
    [DataRow("1000", -31)]
    [DataRow("99999", 0)]
    [DataRow("-18", -18)]
    public void TheLoudnessOfOlderVersionsIsConverted(string saved, int expected)
    {
        // whatever the version of the file is
        foreach (var version in new[] { 1, 2 })
        {
            Write("global.cfg", $"[Client Settings]\nVersion={version}\nIncomingAudioAGCTarget={saved}\n");
            var store = NewStore();
            Assert.AreEqual(expected, store.Current.IncomingAudioAGCTarget);
            store.Update(s => s with { IncomingAudioAGCTarget = -20 });
            Assert.AreEqual(-20, NewStore().Current.IncomingAudioAGCTarget);
            StringAssert.Contains(Read("global.cfg"), "IncomingAudioAGCTarget=-20");
        }
    }
}
