using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Client.UI.ClientWindow.ClientSettingsControl;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Tests.UI;

[TestClass]
public class ClientSettingsViewModelTests
{
    private string _dir;
    private ClientSettingsStore _settings;
    private ClientSettingsViewModel _viewModel;

    [TestInitialize]
    public void Init()
    {
        _dir = Path.Combine(Path.GetTempPath(), "srs-viewmodel-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _settings = new ClientSettingsStore(_dir);
        _viewModel = new ClientSettingsViewModel(_settings);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _settings.Dispose();
        Directory.Delete(_dir, true);
    }

    [TestMethod]
    public void TheTxEndSwitchIsForTxEnd() // was known bug #40
    {
        _viewModel.RadioTxEnd = false;
        Assert.IsFalse(_settings.Profiles.Current.RadioTxEndEffect);
        Assert.IsTrue(_settings.Profiles.Current.RadioRxEndEffect);
        Assert.IsTrue(_viewModel.RadioRxEnd);
    }

    [TestMethod]
    public void SelectingAProfileUpdatesEverythingThatDiffers() // was known bug #41
    {
        // a profile in which every setting differs from the default
        _settings.Profiles.Add("Hornet");
        _settings.Profiles.Select("Hornet");
        var map = ProfileSettings.Map;
        var different = map.ToDictionary(new ProfileSettings(), map.Keys.ToHashSet())
            .ToDictionary(kv => kv.Key, kv => kv.Value switch
            {
                "true" => "false", "false" => "true", _ when kv.Key == "ServerPresetSelection" => "USE_CLIENT_ONLY",
                _ => "0.25"
            });
        _settings.Profiles.Update(s => map.Apply(s, different, map.Keys.ToHashSet()));
        _settings.Profiles.Select("default");

        var before = Values();
        var notified = new HashSet<string>();
        _viewModel.PropertyChanged += (_, e) => notified.Add(e.PropertyName);
        _viewModel.SelectedProfile = "Hornet";
        var after = Values();

        var changed = before.Keys.Where(name => !Equals(before[name], after[name])).ToList();
        Assert.IsGreaterThan(40, changed.Count);
        Assert.AreEqual("", string.Join(", ", changed.Except(notified)));
    }

    private Dictionary<string, object> Values()
    {
        // the sound effects themselves come from the installation's folder
        return typeof(ClientSettingsViewModel).GetProperties()
            .Where(p => p.PropertyType.IsValueType || p.PropertyType == typeof(string))
            .ToDictionary(p => p.Name, p => p.GetValue(_viewModel));
    }
}
