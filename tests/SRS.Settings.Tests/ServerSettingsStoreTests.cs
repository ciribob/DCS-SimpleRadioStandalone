using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Settings;
using SRS.Tests.Support;

namespace SRS.Settings.Tests;

/// <summary>
///     server.cfg: the defaults, what a fresh server writes, what clients are sent, and that files from older
///     versions keep working. The expected defaults and wire format were captured from the 2.4.1.0 code.
/// </summary>
[TestClass]
public class ServerSettingsStoreTests
{
    private string _cfg;
    private string _dir;

    [TestInitialize]
    public void Init()
    {
        _dir = Path.Combine(Path.GetTempPath(), "srs-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
        _cfg = Path.Combine(_dir, "server.cfg");
    }

    [TestCleanup]
    public void Cleanup()
    {
        Directory.Delete(_dir, true);
    }

    [TestMethod]
    public void DefaultValues()
    {
        var all = ServerSettings.Map.ToDictionary(new ServerSettings(), ServerSettings.Map.Keys.ToHashSet());
        Golden.AssertText("server_defaults.txt", MaskApiKey(Lines(all)));
    }

    [TestMethod]
    public void DefaultHttpApiKeyIsRandom()
    {
        // a fixed default key would let anyone use the HTTP admin API of a server that never set one
        Assert.AreEqual(22, new ServerSettings().HttpServerApiKey.Length);
        Assert.AreNotEqual(new ServerSettings().HttpServerApiKey, new ServerSettings().HttpServerApiKey);
    }

    [TestMethod]
    public void TheApiKeyIsKeptAcrossRestarts()
    {
        string key;
        using (var store = Open()) key = store.Current.HttpServerApiKey;
        using (var store = Open()) Assert.AreEqual(key, store.Current.HttpServerApiKey);
    }

    [TestMethod]
    public void AFreshServerWritesEverySettingToItsFile()
    {
        Open().Dispose();
        Golden.AssertText("fresh_server.cfg", MaskApiKey(File.ReadAllText(_cfg)));
    }

    [TestMethod]
    public void SettingsSentToClients()
    {
        using var store = Open();
        store.Update(s => s with { CoalitionAudioSecurity = true, LineOfSightEnabled = true });
        Golden.AssertText("settings_sent_to_clients.txt", Lines(store.ToClientSettings()));
    }

    [TestMethod]
    public void ClientsAreNeverSentSecrets()
    {
        using var store = Open();
        store.Update(s => s with
        {
            ExternalAWACSBluePassword = "secret1", ExternalAWACSRedPassword = "secret2", HttpServerApiKey = "secret3"
        });

        foreach (var (key, value) in store.ToClientSettings())
        {
            Assert.IsFalse(key.Contains("PASSWORD") || key.Contains("API_KEY") || key.Contains("HTTP"), key);
            Assert.IsFalse(value.Contains("secret"), key);
        }
    }

    [TestMethod]
    public void AnExistingFileKeepsItsMeaningAndLayout()
    {
        File.WriteAllText(_cfg, Golden.ReadText("existing_server.cfg"));

        using (var store = Open())
        {
            Assert.AreEqual(5010, store.Current.Port);
            Assert.IsTrue(store.Current.CoalitionAudioSecurity);
            Assert.AreEqual("blue-pass", store.Current.ExternalAWACSBluePassword);
        }

        Golden.AssertText("existing_server_after_save.cfg", MaskApiKey(File.ReadAllText(_cfg)));
    }

    [TestMethod]
    public void TheOriginalFileIsKeptWhenAnOlderOneIsFirstSaved()
    {
        var original = Golden.ReadText("existing_server.cfg");
        File.WriteAllText(_cfg, original);

        Open().Dispose();
        Assert.AreEqual(original, File.ReadAllText(_cfg + ".old-format.bak"));

        using (var store = Open()) store.Update(s => s with { Port = 5011 });
        Assert.AreEqual(original, File.ReadAllText(_cfg + ".old-format.bak"));
    }

    [TestMethod]
    public void AFreshFileHasNothingToBackUp()
    {
        Open().Dispose();
        using (var store = Open()) store.Update(s => s with { Port = 5011 });
        CollectionAssert.AreEqual(new[] { _cfg }, Directory.GetFiles(_dir));
    }

    [TestMethod]
    public void BrokenLinesDontLoseTheOtherSettings() // 2.4.1.0 reset the whole file
    {
        const string broken = "[Server Settings]\nSERVER_PORT = 5010\nthis is not a setting\nUPNP_ENABLED = false\n";
        File.WriteAllText(_cfg, broken);

        using var store = Open();
        Assert.AreEqual(5010, store.Current.Port);
        Assert.IsFalse(store.Current.UpnpEnabled);
        Assert.AreEqual(broken, File.ReadAllText(_cfg + ".bak"));
    }

    [TestMethod]
    public void AValueThatMakesNoSenseFallsBackToItsDefault() // 2.4.1.0 threw when the setting was used
    {
        File.WriteAllText(_cfg, "[Server Settings]\nSERVER_PORT = 99999\nUPNP_ENABLED = maybe\n" +
                                "[General Settings]\nLOS_ENABLED = YES\n");

        using var store = Open();
        Assert.AreEqual(5002, store.Current.Port);
        Assert.IsTrue(store.Current.UpnpEnabled);
        Assert.IsTrue(store.Current.LineOfSightEnabled);
    }

    [TestMethod]
    public void ASwitchWithoutAValueIsOff() // was known bug #193
    {
        File.WriteAllText(_cfg, "[Server Settings]\nUPNP_ENABLED=\nSERVER_PORT=\n");
        using var store = Open();
        Assert.IsFalse(store.Current.UpnpEnabled);
        Assert.AreEqual(5002, store.Current.Port);
    }

    [TestMethod]
    public void TheOldPortSettingIsMigrated()
    {
        File.WriteAllText(_cfg, "[Server Settings]\nport = 5020\n");

        using (var store = Open()) Assert.AreEqual(5020, store.Current.Port);
        StringAssert.Contains(File.ReadAllText(_cfg), "SERVER_PORT=5020");
        Assert.IsFalse(Regex.IsMatch(File.ReadAllText(_cfg), @"(?m)^port\b"));
    }

    [TestMethod]
    public void ChangesAreSavedInTheBackgroundAndAnnouncedOnce()
    {
        using var store = Open();
        var changes = new List<(int, int)>();
        store.Changed += (old, now) => changes.Add((old.Port, now.Port));

        store.Update(s => s with { Port = 5011 });
        store.Update(s => s with { Port = 5011 }); // no change

        CollectionAssert.AreEqual(new[] { (5002, 5011) }, changes);
        Assert.IsTrue(SpinWait.SpinUntil(() => ReadShared().Contains("SERVER_PORT=5011"), 5000));
        Assert.IsFalse(File.Exists(_cfg + ".tmp"));
    }

    [TestMethod]
    public void ManyThreadsCanChangeSettingsAtOnce()
    {
        using (var store = Open())
        {
            var threads = Enumerable.Range(0, 8).Select(_ => new Thread(() =>
            {
                for (var i = 0; i < 200; i++)
                    store.Update(s => s with { RetransmissionNodeLimit = s.RetransmissionNodeLimit + 1 });
            })).ToList();
            threads.ForEach(t => t.Start());
            threads.ForEach(t => t.Join());
        }

        using (var store = Open()) Assert.AreEqual(1600, store.Current.RetransmissionNodeLimit);
    }

    [TestMethod]
    public void PasswordsWithAwkwardCharactersComeBackExactly() // were known bugs #17 and #18
    {
        foreach (var password in new[]
                     { "p@ss=word", "\"quoted\"", "has # hash", " spaced ", "semi;colon", "{x}", "\"", "a\\", "{a,b}" })
        {
            using (var store = Open()) store.Update(s => s with { ExternalAWACSBluePassword = password });
            using (var store = Open()) Assert.AreEqual(password, store.Current.ExternalAWACSBluePassword);
        }
    }

    private ServerSettingsStore Open()
    {
        return new ServerSettingsStore(_cfg);
    }

    private string ReadShared()
    {
        try
        {
            return File.ReadAllText(_cfg);
        }
        catch (IOException) // just being replaced
        {
            return "";
        }
    }

    [TestMethod]
    public void ASaveBlockedByAnotherProgramIsRetried()
    {
        using var store = Open();
        using (new FileStream(_cfg, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            store.Update(s => s with { Port = 5011 });
            store.Flush();
        }

        Assert.IsTrue(SpinWait.SpinUntil(() => ReadShared().Contains("SERVER_PORT=5011"), 10000));
    }

    private static string Lines(Dictionary<string, string> settings)
    {
        return string.Join("\n",
            settings.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => $"{kv.Key}={kv.Value}"));
    }

    // random, so masked in golden copies
    private static string MaskApiKey(string text)
    {
        return Regex.Replace(text, @"(HTTP_SERVER_API_KEY\s*=\s*)\S+", "$1<random>");
    }
}