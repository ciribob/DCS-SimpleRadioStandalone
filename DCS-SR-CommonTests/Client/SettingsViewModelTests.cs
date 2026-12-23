using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.ViewModels;
using SRS.Settings;
using SRS.Settings.Input;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Client;

/// <summary>The settings and controls pages without the windows.</summary>
[TestClass]
public class SettingsViewModelTests
{
    private readonly FakeDesktop _desktop = new();
    private readonly FakeKeys _keys = new();
    private DirectoryInfo _folder;
    private SettingsViewModel _page;
    private ClientSettingsStore _settings;

    private string Log => string.Join(", ", _desktop.Log);

    [TestInitialize]
    public void Init()
    {
        _folder = Directory.CreateTempSubdirectory("srs-settings-page-");
        _settings = new ClientSettingsStore(_folder.FullName + Path.DirectorySeparatorChar);
        _page = new SettingsViewModel(_settings, _desktop, _desktop);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _settings.Dispose();
        _folder.Delete(true);
    }

    /// <summary>Recorded with the page before it was moved here. It saves the same.</summary>
    [TestMethod]
    public void EverySettingIsSavedAsRecorded()
    {
        string[] asked = ["ExpandInputDevices", "AllowXInputController", "RequireAdminToggle", "SelectedProfile"];
        var log = new StringBuilder();
        foreach (var property in Values().Keys.Except(asked).Order(StringComparer.Ordinal)
                     .Select(name => typeof(SettingsViewModel).GetProperty(name)).Where(p => p.CanWrite))
        foreach (var value in ValuesFor(property))
        {
            var (settings, app, profile) = (_settings.Current, AppSettings.In(_settings).Current, _settings.Profiles.Current);
            property.SetValue(_page, value);
            log.AppendLine(FormattableString.Invariant(
                $"{property.Name} = {value}: {Changes(settings, _settings.Current)}{Changes(app, AppSettings.In(_settings).Current)}{Changes(profile, _settings.Profiles.Current)} -> {property.GetValue(_page)}"));
        }

        string[] profiles =
        [
            "F-16C", "FA-18C_hornet", "UH-1H", "UH-1H_2", "F-14B_1", "F-14B_2", "Mi 24", "a10", "Ka-50_3", "MIG-29 S"
        ];
        string[] aircraft =
        [
            "F-16C_50", "FA-18C_hornet", "FA-18C", "UH-1H", "F-14B", "F-14A-135-GR", "Mi-24P", "A-10C_2", "A-10A",
            "Ka-50", "Ka-50_3", "MiG-29S", " uh-1h ", "", "SA342M"
        ];
        foreach (var name in profiles) _settings.Profiles.Add(name);
        foreach (var name in aircraft)
            for (var seat = 0; seat < 3; seat++)
                log.AppendLine($"{name} seat {seat}: {_settings.Profiles.NameFor(name, seat)}");
        Golden.AssertText("settings-page.txt", log.ToString());
    }

    [TestMethod]
    public void EveryRadioHasItsOwnBalance()
    {
        for (var radio = 0; radio <= 10; radio++)
            typeof(SettingsViewModel).GetProperty(radio == 0 ? "Intercom" : $"RadioChannel{radio}")!
                .SetValue(_page, radio / 20f);
        for (var radio = 0; radio <= 10; radio++)
            Assert.AreEqual(radio / 20f, _settings.Profiles.Current.Balance(radio), $"Radio {radio}");
    }

    [TestMethod]
    public void AProfileInAnotherAlphabetIsOnlyForItself() // was known bug #119
    {
        _settings.Profiles.Add("Вертолёт");
        Assert.AreEqual("default", _settings.Profiles.NameFor("F-16C_50", 0));
        Assert.AreEqual("default", _settings.Profiles.NameFor(null, 0));
    }

    [TestMethod]
    public void TheTxEndSwitchIsForTxEnd() // was known bug #40
    {
        _page.RadioTxEnd = false;
        Assert.IsFalse(_settings.Profiles.Current.RadioTxEndEffect);
        Assert.IsTrue(_settings.Profiles.Current.RadioRxEndEffect);
        Assert.IsTrue(_page.RadioRxEnd);
    }

    [TestMethod]
    public void AnotherProfileUpdatesEverything() // was known bug #41
    {
        _settings.Profiles.Add("Hornet");
        var notified = new List<string>();
        _page.PropertyChanged += (_, e) => notified.Add(e.PropertyName);
        _page.SelectedProfile = "Hornet";
        CollectionAssert.AreEqual(new[] { "" }, notified, "An empty name stands for all properties");

        notified.Clear();
        _page.SelectedProfile = null; // a list that gets new entries
        Assert.AreEqual("Hornet", _page.SelectedProfile);
        Assert.IsEmpty(notified);
        _settings.Profiles.Select("default"); // the game
        Assert.HasCount(1, notified);
    }

    [TestMethod]
    public async Task ProfilesAreManaged()
    {
        _desktop.Names.Enqueue("Hornet");
        await _page.CreateProfileCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { "default", "Hornet" }, _page.AvailableProfiles.ToList());
        Assert.AreEqual("default", _page.SelectedProfile);

        _page.SelectedProfile = "Hornet";
        _page.PTTReleaseDelay = 250;
        _desktop.Names.Enqueue("hornet"); // taken
        _desktop.Names.Enqueue("Viper");
        await _page.CopyProfileCommand.ExecuteAsync(null);
        _page.SelectedProfile = "Viper";
        Assert.AreEqual(250f, _page.PTTReleaseDelay);

        _desktop.Names.Enqueue("VIPER"); // only its case
        await _page.RenameProfileCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { "default", "Hornet", "VIPER" }, _page.AvailableProfiles.ToList());

        _page.SelectedProfile = "Hornet";
        await _page.DeleteProfileCommand.ExecuteAsync(null);
        Assert.HasCount(3, _page.AvailableProfiles, "Changed their mind");
        _desktop.Answer = true;
        await _page.DeleteProfileCommand.ExecuteAsync(null);
        CollectionAssert.AreEqual(new[] { "default", "VIPER" }, _page.AvailableProfiles.ToList());
        Assert.AreEqual("default", _page.SelectedProfile);

        await _page.DeleteProfileCommand.ExecuteAsync(null);
        await _page.RenameProfileCommand.ExecuteAsync(null);
        _desktop.Names.Enqueue(" ");
        await _page.CreateProfileCommand.ExecuteAsync(null);
        await _page.CreateProfileCommand.ExecuteAsync(null); // gives up
        Assert.HasCount(2, _page.AvailableProfiles);
        Assert.AreEqual("name for new?, name for new?, hornet is taken, name for Viper?, delete Hornet?, " +
                        "delete Hornet?, error Cannot delete the default input!, " +
                        "error Cannot rename the default input!, name for new?, name for new?", Log);
    }

    [TestMethod]
    public void SomeSettingsAskOrTellFirst()
    {
        _page.RequireAdminToggle = true;
        Assert.IsFalse(AppSettings.In(_settings).Current.RequireAdmin);
        _desktop.Answer = true;
        _page.RequireAdminToggle = true;
        Assert.IsTrue(AppSettings.In(_settings).Current.RequireAdmin);
        _page.RequireAdminToggle = false;
        Assert.IsFalse(AppSettings.In(_settings).Current.RequireAdmin);

        _page.ExpandInputDevices = true;
        _page.AllowXInputController = true;
        _page.DarkModeEnabled = true;
        _page.ResetOverlayCommand.Execute(null);
        _page.SetSRSPathCommand.Execute(null);
        Assert.IsTrue(_settings.Current is { ExpandControls: true, AllowXInputController: true });
        Assert.AreEqual("admin?, admin?, restart for controls, restart for controllers, dark, reset overlay, folder",
            Log);
    }

    [TestMethod]
    public void AnUnreadableRecordingQualityIsTheNormalOne()
    {
        _settings.Update(s => s with { RecordingQuality = "best" });
        Assert.AreEqual(3, _page.RecordingQuality);
    }

    [TestMethod]
    public async Task KeysAreSetAndCleared()
    {
        var page = new KeysViewModel(_settings, _keys, _desktop);
        var (key, modifier) = page.Actions[0];
        Assert.AreEqual(("PTT", null, null), (key.Name, key.Device, key.Button));

        var setting = key.SetCommand.ExecuteAsync(null);
        Assert.IsFalse(key.CanChange);
        _keys.Press("Stick", 4);
        await setting;
        Assert.AreEqual(("Stick", "key 4", true), (key.Device, key.Button, key.CanChange));
        Assert.AreEqual(4, _settings.Profiles.Bindings[InputBinding.Ptt].Button);

        setting = modifier.SetCommand.ExecuteAsync(null);
        _keys.Press("Stick", 5);
        await setting;
        Assert.AreEqual(5, _settings.Profiles.Bindings[InputBinding.ModifierPtt].Button);

        key.ClearCommand.Execute(null);
        Assert.IsNull(key.Device);
        Assert.IsFalse(_settings.Profiles.Bindings.ContainsKey(InputBinding.Ptt));
        Assert.AreEqual("Stick", modifier.Device);
    }

    [TestMethod]
    public async Task OnlyTheLastOneWaitsForAKey()
    {
        var page = new KeysViewModel(_settings, _keys, _desktop);
        var (first, second) = (page.Actions[0].Key, page.Actions[1].Key);
        var waiting = first.SetCommand.ExecuteAsync(null);
        var setting = second.SetCommand.ExecuteAsync(null);
        await waiting;
        Assert.IsTrue(first is { CanChange: true, Device: null });
        _keys.Press("Stick", 4);
        await setting;
        Assert.AreEqual("Stick", second.Device);
        Assert.HasCount(1, _settings.Profiles.Bindings);
    }

    [TestMethod]
    public async Task KeysFollowTheProfile() // was known bug #117
    {
        _settings.Profiles.Add("Hornet");
        _settings.Profiles.SetBinding(new InputDevice { InputBind = InputBinding.Ptt, DeviceName = "Stick" });
        var page = new KeysViewModel(_settings, _keys, _desktop);
        Assert.AreEqual("Stick", page.Actions[0].Key.Device);
        _settings.Profiles.Select("Hornet");
        Assert.IsNull(page.Actions[0].Key.Device);
        _settings.Profiles.Select("default");
        Assert.AreEqual("Stick", page.Actions[0].Key.Device);

        await page.RescanCommand.ExecuteAsync(null);
        Assert.AreEqual((1, "rescan"), (_keys.Rescans, Log));
    }

    private Dictionary<string, object> Values()
    {
        // the sound effects themselves come from the installation's folder
        return typeof(SettingsViewModel).GetProperties()
            .Where(p => p.PropertyType.IsValueType || p.PropertyType == typeof(string))
            .ToDictionary(p => p.Name, p => p.GetValue(_page));
    }

    private IEnumerable<object> ValuesFor(PropertyInfo property)
    {
        var now = property.GetValue(_page);
        return now switch
        {
            bool on => [!on, on],
            int => [1, 7],
            float => [25f, 150f, -5f],
            double => [25d, 150d],
            string => ["opus"],
            _ => Enum.GetValues(property.PropertyType).Cast<object>()
        };
    }

    private static string Changes(object before, object after)
    {
        return string.Concat(before.GetType().GetProperties().Where(p => p.GetIndexParameters().Length == 0)
            .Select(p => (p.Name, Before: Text(p.GetValue(before)), After: Text(p.GetValue(after))))
            .Where(p => p.Before != p.After).Select(p => $" {p.Name}={p.After}"));
    }

    private static string Text(object value)
    {
        return value is not string && value is IEnumerable list
            ? string.Join("|", list.Cast<object>().Select(Text))
            : FormattableString.Invariant($"{value}");
    }
}