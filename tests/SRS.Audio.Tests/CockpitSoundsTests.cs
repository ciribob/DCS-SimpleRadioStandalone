using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.Wave;

namespace SRS.Audio.Tests;

/// <summary>The sounds that come with SRS, and the aircraft scripts that name them.</summary>
[TestClass]
public class CockpitSoundsTests
{
    private static readonly string[] Sounds = Directory.GetFiles(
        Path.Combine(Repository(), "src", "SRS.Audio", "Files", "AudioEffects", "Ambient"), "*.wav");

    [TestMethod]
    public void EveryAircraftNamesASoundThatExists() // was known bug #251
    {
        var scripts = Path.Combine(Repository(), "Scripts", "DCS-SRS", "Scripts");
        var names = Directory.GetFiles(scripts, "*.lua", SearchOption.AllDirectories)
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), "abType *= *['\"]([^'\"]+)['\"]"))
            .Select(match => match.Groups[1].Value).Distinct().ToList();

        Assert.IsNotEmpty(names);
        var missing = names.Except(Sounds.Select(Path.GetFileNameWithoutExtension), StringComparer.OrdinalIgnoreCase);
        Assert.AreEqual("", string.Join(", ", missing));
    }

    /// <summary>SRS looks for them in lower case, and on Linux F15.wav is another file than f15.wav.</summary>
    [TestMethod]
    public void SoundsAreInLowerCase() // was known bug #267
    {
        var wrong = Sounds.Select(Path.GetFileName).Where(name => name != name!.ToLowerInvariant());
        Assert.AreEqual("", string.Join(", ", wrong));
    }

    [TestMethod]
    public void EverySoundHasTheFormatThatSRSCanPlay()
    {
        foreach (var sound in Sounds)
        {
            using var reader = new WaveFileReader(sound);
            Assert.AreEqual(new WaveFormat(48000, 16, 1), reader.WaveFormat, sound);
        }
    }

    private static string Repository([CallerFilePath] string file = "")
    {
        return Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, "..", ".."));
    }
}
