using System;
using System.IO;
using System.Linq;
using System.Text;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Settings;

/// <summary>
///     Pins how today's settings files handle awkward strings: player names, passwords and arrays containing
///     = - " { } , # ; and the like. SharpConfig has caused bugs here before (commit 730bf2f1). The golden file
///     records, for each value and each way the stores write it, exactly what lands in the file and what
///     comes back after a reload. The replacement INI code must read every one of these files the same way,
///     and should fix the round trips marked LOST.
/// </summary>
[TestClass]
[DoNotParallelize]
public class SpecialCharacterSettingsTests
{
    private static readonly string[] AwkwardValues =
    {
        "Plain Name",
        "-=JTF=- Viper",
        "Name=With=Equals",
        "\"Quoted\" Pilot",
        "Pilot \"Maverick\" Mitchell",
        "'Single' quotes",
        "Back\\slash\\Name",
        "{Braces} Squadron",
        "{JTF}",
        "{JTF} Viper {1}",
        "Comma, Separated",
        "Hash # comment?",
        "Semi ; colon",
        "[Section] like",
        "  leading and trailing spaces  ",
        "Tab\tinside",
        "Ünïcödé Pïlöt 飞行员",
        "",
        "\"",
        "=",
        "#",
        "a\"b\"c",
        "\"Fully quoted\"",
    };

    private string _dir;

    [TestInitialize]
    public void Init()
    {
        _dir = Path.Combine(Path.GetTempPath(), "srs-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_dir);
    }

    [TestCleanup]
    public void Cleanup()
    {
        Directory.Delete(_dir, true);
    }

    private static string Show(string s)
    {
        return s == null ? "<null>" : "«" + s.Replace("\t", "\\t") + "»";
    }

    private string RoundTrip(Action<SharpConfig.Setting> write, Func<SharpConfig.Setting, string> read,
        out string line)
    {
        var path = Path.Combine(_dir, "t.cfg");
        var cfg = new SharpConfig.Configuration();
        cfg["S"].Add(new SharpConfig.Setting("K", ""));
        write(cfg["S"]["K"]);
        cfg.SaveToFile(path);
        line = File.ReadAllLines(path).FirstOrDefault(l => l.TrimStart().StartsWith("K")) ?? "<no line>";
        return read(SharpConfig.Configuration.LoadFromFile(path)["S"]["K"]);
    }

    [TestMethod]
    public void HowSharpConfigStoresAwkwardStrings()
    {
        var sb = new StringBuilder();
        foreach (var value in AwkwardValues)
        {
            sb.AppendLine($"value {Show(value)}");

            // the client's player name path (SetClientSetting(..., raw: true) then .RawValue)
            var back = RoundTrip(s => s.RawValue = value, s => s.RawValue, out var line);
            sb.AppendLine($"  RawValue    file: {line}");
            sb.AppendLine($"              back: {Show(back)}{(back == value ? "" : "   LOST")}");

            // the default path: server passwords, frequencies, device names (.StringValue both ways)
            try
            {
                back = RoundTrip(s => s.StringValue = value, s => s.StringValue, out line);
                sb.AppendLine($"  StringValue file: {line}");
                sb.AppendLine($"              back: {Show(back)}{(back == value ? "" : "   LOST")}");
            }
            catch (Exception e)
            {
                sb.AppendLine($"  StringValue THROWS {e.GetType().Name}");
            }
        }

        Golden.AssertText("sharpconfig_awkward_strings.txt", sb.ToString().Replace("\r\n", "\n"));
    }

    [TestMethod]
    public void HowSharpConfigStoresAwkwardArrays()
    {
        // e.g. the client's SettingsProfiles list, written with StringValueArray
        var arrays = new[]
        {
            new[] { "default", "Hornet", "Viper" },
            new[] { "My, Profile", "Other" },
            new[] { "{braced}", "}" },
            new[] { "\"quoted\"", "x" },
            new[] { "" },
            Array.Empty<string>(),
            new[] { "  spaced  ", "-=JTF=-" },
        };

        var sb = new StringBuilder();
        foreach (var arr in arrays)
        {
            var path = Path.Combine(_dir, "a.cfg");
            var cfg = new SharpConfig.Configuration();
            cfg["S"].Add(new SharpConfig.Setting("K", ""));
            string line, back;
            try
            {
                cfg["S"]["K"].StringValueArray = arr;
                cfg.SaveToFile(path);
                line = File.ReadAllLines(path).FirstOrDefault(l => l.TrimStart().StartsWith("K")) ?? "<no line>";
                var got = SharpConfig.Configuration.LoadFromFile(path)["S"]["K"].StringValueArray;
                back = "[" + string.Join(" | ", got.Select(Show)) + "]" + (got.SequenceEqual(arr) ? "" : "   LOST");
            }
            catch (Exception e)
            {
                line = "";
                back = "THROWS " + e.GetType().Name;
            }

            sb.AppendLine($"array [{string.Join(" | ", arr.Select(Show))}]");
            sb.AppendLine($"  file: {line}");
            sb.AppendLine($"  back: {back}");
        }

        Golden.AssertText("sharpconfig_awkward_arrays.txt", sb.ToString().Replace("\r\n", "\n"));
    }

    [TestMethod]
    public void ServerPasswordsWithAwkwardCharacters()
    {
        // EAM passwords go through ServerSettingsStore and are compared as-is when a client joins
        var original = ServerSettingsStore.CFG_FILE_NAME;
        ServerSettingsStore.CFG_FILE_NAME = Path.Combine(_dir, "server.cfg");
        try
        {
            var sb = new StringBuilder();
            foreach (var pw in new[] { "p@ss=word", "\"quoted\"", "has # hash", " spaced ", "semi;colon", "{x}" })
            {
                var store = new ServerSettingsStore();
                store.SetExternalAWACSModeSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE_BLUE_PASSWORD, pw);
                try
                {
                    var reloaded = new ServerSettingsStore()
                        .GetExternalAWACSModeSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE_BLUE_PASSWORD).StringValue;
                    sb.AppendLine($"{Show(pw)} -> {Show(reloaded)}{(reloaded == pw ? "" : "   LOST")}");
                }
                catch (Exception e)
                {
                    sb.AppendLine($"{Show(pw)} -> THROWS {e.GetType().Name} when read back");
                }
            }

            Golden.AssertText("server_password_round_trip.txt", sb.ToString().Replace("\r\n", "\n"));
        }
        finally
        {
            ServerSettingsStore.CFG_FILE_NAME = original;
        }
    }
}
