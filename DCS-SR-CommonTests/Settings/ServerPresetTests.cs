using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Settings;

/// <summary>What clients are sent of the files in the server's Presets folder.</summary>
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

    private string Read(string file, string radio, params string[] lines)
    {
        File.WriteAllLines(Path.Combine(_dir, "Presets", file), lines);
        using var store = new ServerSettingsStore(Path.Combine(_dir, "server.cfg"));
        store.Update(s => s with { PresetsEnabled = true });
        var sent = store.ToClientSettings()["SERVER_PRESETS"];
        var presets = JsonSerializer.Deserialize<Dictionary<string, List<ServerPresetChannel>>>(sent);
        return string.Join(",", presets[radio].Select(p =>
            p.Name + "=" + p.Frequency.ToString(CultureInfo.InvariantCulture)));
    }
}
