using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Files;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SharpConfig;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Settings;

/// <summary>
///     ConfigFile replaced SharpConfig, so SharpConfig is the reference here: every file it could read must mean the
///     same now, and what ConfigFile writes must still be readable by the SRS versions that use SharpConfig.
/// </summary>
[TestClass]
public class ConfigFileTests
{
    private static readonly string[] Fragments =
    {
        "[", "]", "{", "}", "\"", "\\", "\\\"", "=", "#", ";", ",", " ", "  ", "\t", "a", "Key", "key", "1.5", "true",
        "[S]", "[T]", "{a,b}", "\"x y\"", "[[", "]]", "\n", "\n", "\nK=", "\nL = ", "\n[S]\n", "\n[s]\n", "\n# c\n",
        "é飞",
    };

    private static string RandomText(Random random, int max)
    {
        return string.Concat(Enumerable.Range(0, random.Next(max + 1))
            .Select(_ => Fragments[random.Next(Fragments.Length)]));
    }

    private static string RandomValue(Random random, int max)
    {
        return RandomText(random, max).Replace("\n", "");
    }

    [TestMethod]
    public void EveryFileSharpConfigCanReadMeansTheSame()
    {
        var random = new Random(1);
        var compared = 0;
        var lists = 0;
        for (var i = 0; i < 300_000; i++)
        {
            var text = "[S]\nK=" + RandomText(random, 12);
            Configuration expected;
            try
            {
                expected = Configuration.LoadFromString(text);
            }
            catch (Exception e) when (e is ParserException or ArgumentNullException)
            {
                continue;
            }

            var actual = ConfigFile.Parse(text);
            Assert.AreEqual(0, actual.Problems.Count, text);
            foreach (var section in expected.Where(s => s.Name.Length > 0)) // [] has no name to ask for
            foreach (var setting in section)
            {
                // the first of each name is the one that counts
                if (!expected[section.Name].Contains(setting.Name))
                {
                    Assert.IsNull(actual.Get(section.Name, setting.Name), text);
                    continue;
                }

                var first = expected[section.Name][setting.Name];
                var raw = first.RawValue;
                // the form we save awkward values in; SharpConfig itself loses the end of these
                if (raw.StartsWith("\\\"")) continue;
                var isBlock = raw.StartsWith("[[") && raw.EndsWith("]]") && raw.Contains('\n');
                var value = actual.Get(section.Name, setting.Name);
                Assert.AreEqual(isBlock ? BlockText(raw) : raw, value, $"[{section.Name}] {setting.Name} in:\n{text}");
                compared++;

                if (isBlock || raw.Contains("\\\"")) continue;
                var list = ListOrNull(first);
                CollectionAssert.AreEqual(list, actual.GetArray(section.Name, setting.Name), $"list {raw}");
                if (list is { Length: > 0 }) lists++;
            }
        }

        Assert.IsTrue(compared > 100_000 && lists > 1000, $"compared {compared} values, {lists} lists");
    }

    private static string BlockText(string raw)
    {
        return string.Join(Environment.NewLine, raw.Split(Environment.NewLine)[1..^1]);
    }

    private static string[] ListOrNull(SharpConfig.Setting setting)
    {
        try
        {
            return setting.IsArray ? setting.StringValueArray : null;
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentOutOfRangeException
                                      or IndexOutOfRangeException)
        {
            return null;
        }
    }

    [TestMethod]
    public void EveryValueReadsBackExactly() // was known bugs #17 and #18
    {
        var random = new Random(2);
        for (var i = 0; i < 200_000; i++)
        {
            var value = RandomText(random, 8);
            var file = new ConfigFile();
            file.Set("S", "K", value);
            file.Set("S", "After", "ok");

            var saved = file.ToString();
            var back = ConfigFile.Parse(saved);
            Assert.AreEqual(value, back.Get("S", "K"), saved);
            Assert.AreEqual("ok", back.Get("S", "After"), saved);
            Assert.AreEqual(0, back.Problems.Count, saved);
        }
    }

    [TestMethod]
    public void EveryListReadsBackExactly() // was known bug #19
    {
        var random = new Random(3);
        for (var i = 0; i < 100_000; i++)
        {
            var values = Enumerable.Range(0, random.Next(4)).Select(_ => RandomValue(random, 5)).ToArray();
            var file = new ConfigFile();
            file.SetArray("S", "K", values);

            var saved = file.ToString();
            CollectionAssert.AreEqual(values, ConfigFile.Parse(saved).GetArray("S", "K"), saved);
        }
    }

    [TestMethod]
    public void OlderVersionsReadWhatWeWriteWheneverTheyCould()
    {
        var random = new Random(4);
        var same = 0;
        for (var i = 0; i < 100_000; i++)
        {
            var value = RandomValue(random, 6);
            var old = new Configuration();
            old["S"].Add(new SharpConfig.Setting("K", ""));
            old["S"]["K"].RawValue = value;

            string oldText, oldBack;
            try
            {
                oldText = old.SaveToString();
                oldBack = Configuration.LoadFromString(oldText)["S"]["K"].RawValue;
            }
            catch (Exception e) when (e is ParserException or ArgumentNullException)
            {
                continue;
            }

            if (oldBack != value) continue; // SharpConfig loses this one itself

            var file = new ConfigFile();
            file.Set("S", "K", value);
            Assert.AreEqual(value, Configuration.LoadFromString(file.ToString())["S"]["K"].RawValue, oldText);
            same++;
        }

        Assert.IsTrue(same > 30_000, $"{same} values compared");
    }

    [TestMethod]
    public void EverythingThatIsNotChangedStaysAsItWas()
    {
        const string text = "; my server\r\n\r\n[General Settings]\r\n  LOS_ENABLED = true   # keep this on\r\n" +
                            "UNKNOWN_SETTING=\"from a newer version\"\r\n\r\n\r\n[Server Settings]\r\n# the port\r\nSERVER_PORT=5002\r\n";
        var file = ConfigFile.Parse(text);
        file.Set("General Settings", "LOS_ENABLED", "true");
        Assert.AreEqual(text.ReplaceLineEndings(), file.ToString());

        file.Set("General Settings", "LOS_ENABLED", "false");
        file.Set("General Settings", "NEW", "1");
        file.Set("Server Settings", "NEW", "2");
        Assert.AreEqual(text.Replace("  LOS_ENABLED = true   # keep", "LOS_ENABLED=false # keep")
                .Replace("version\"\r\n", "version\"\r\nNEW=1\r\n").ReplaceLineEndings() + "NEW=2" +
            Environment.NewLine,
            file.ToString());
    }

    [TestMethod]
    public void OneBadLineDoesNotLoseTheRest()
    {
        var file = ConfigFile.Parse(
            "[General Settings\nLOS_ENABLED=true\nwhat is this\n[Server Settings] oops\nSERVER_PORT=5010");

        Assert.AreEqual(3, file.Problems.Count, string.Join("\n", file.Problems));
        Assert.AreEqual("true", file.Get("General Settings", "LOS_ENABLED"));
        Assert.AreEqual("5010", file.Get("Server Settings", "SERVER_PORT"));

        var saved = file.ToString();
        Assert.AreEqual(0, ConfigFile.Parse(saved).Problems.Count, saved);
        Configuration.LoadFromString(saved); // and older versions can read it again
    }

    [TestMethod]
    public void NamesIgnoreCaseAndSectionsCanBeRemoved()
    {
        var file = ConfigFile.Parse("[Switch1]\nname=x\n\n[Switch2]\nname=y\n");
        Assert.AreEqual("x", file.Get("SWITCH1", "Name"));
        Assert.IsTrue(file.HasSection("switch2"));

        file.RemoveSection("switch1");
        Assert.IsNull(file.Get("Switch1", "name"));
        Assert.AreEqual("y", file.Get("Switch2", "name"));
        CollectionAssert.AreEqual(new[] { new KeyValuePair<string, string>("name", "y") },
            file.Settings("Switch2").ToArray());
    }
}