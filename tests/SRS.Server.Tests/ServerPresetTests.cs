using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Protocol.Player;
using SRS.Server.Core;
using SRS.Settings;
using SRS.Tests.Support;

namespace SRS.Server.Tests;

/// <summary>What clients are told: the settings, and the files in the server's Presets folder.</summary>
[TestClass]
public class ServerPresetTests
{
    private string _dir;

    [TestInitialize]
    public void Init()
    {
        _dir = Directory.CreateTempSubdirectory("srs-preset-tests-").FullName;
        Directory.CreateDirectory(Path.Combine(_dir, "Presets"));
    }

    [TestCleanup]
    public void Cleanup()
    {
        Directory.Delete(_dir, true);
    }

    [TestMethod]
    public void FrequenciesAreSentInMHz()
    {
        Assert.AreEqual("Tower=251.5,132=132", Read("ARC-164 UHF.txt", "arc164uhf",
            " Tower|251.5 ", "", "132", "Not a number|x", "neither"));
    }

    [TestMethod]
    public void EveryMidsChannelIsSent() // was known bug #146: 126 was left out
    {
        Assert.AreEqual("Low | 1=1,High | 126=126,7 | 7=7", Read("MIDS A.txt", "midsa",
            "None|0", "Low|1", "High|126", "Off|127", "7", "Half|1.5"));
    }

    [TestMethod]
    public void SettingsSentToClients()
    {
        var told = Told(s => s with { CoalitionAudioSecurity = true, LineOfSightEnabled = true });
        Golden.AssertText("settings_sent_to_clients.txt",
            string.Join("\n", told.OrderBy(s => s.Key, System.StringComparer.Ordinal).Select(s => $"{s.Key}={s.Value}")));
    }

    [TestMethod]
    public void ClientsAreNeverSentSecrets()
    {
        foreach (var (key, value) in Told(s => s with
                 {
                     ExternalAWACSBluePassword = "secret1", ExternalAWACSRedPassword = "secret2", HttpServerApiKey = "secret3"
                 }))
        {
            Assert.IsFalse(key.Contains("PASSWORD") || key.Contains("API_KEY") || key.Contains("HTTP"), key);
            Assert.IsFalse(value.Contains("secret"), key);
        }
    }

    private Dictionary<string, string> Told(System.Func<ServerSettings, ServerSettings> change)
    {
        return new ServerPresets(Path.Combine(_dir, "Presets")).WithPresets(change(new ServerSettings()));
    }

    private string Read(string file, string radio, params string[] lines)
    {
        File.WriteAllLines(Path.Combine(_dir, "Presets", file), lines);
        var sent = Told(s => s with { PresetsEnabled = true })["SERVER_PRESETS"];
        var presets = JsonSerializer.Deserialize<Dictionary<string, List<ServerPresetChannel>>>(sent);
        return string.Join(",", presets[radio].Select(p =>
            p.Name + "=" + p.Frequency.ToString(CultureInfo.InvariantCulture)));
    }
}
