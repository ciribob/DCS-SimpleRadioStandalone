using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

/// <summary>
///     A text file with a radio's presets, one on each line: "Name|251.5" or only "251.5", in MHz. For MIDS it's the
///     channel instead. Servers and clients have the same files.
/// </summary>
public static partial class PresetFile
{
    public const int LastMidsChannel = 126;
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    /// <summary>The preset files in a folder, by the radio they are for.</summary>
    public static IEnumerable<(string Radio, string Path)> In(string folder)
    {
        foreach (var path in Directory.EnumerateFiles(folder))
            if (Path.GetExtension(path).Equals(".txt", StringComparison.OrdinalIgnoreCase))
                yield return (RadioKey(Path.GetFileNameWithoutExtension(path)), path);
    }

    /// <summary>A radio's name as files are matched to it: only its letters and digits.</summary>
    public static string RadioKey(string name)
    {
        return NotAlphanumeric().Replace(name, "").ToLower();
    }

    public static List<ServerPresetChannel> ReadFrequencies(string path)
    {
        return Read(path, text => double.Parse(text, CultureInfo.InvariantCulture));
    }

    /// <summary>The frequency of each is its channel. Channels that don't exist are left out.</summary>
    public static List<ServerPresetChannel> ReadMidsChannels(string path)
    {
        var channels = Read(path, text => int.Parse(text, CultureInfo.InvariantCulture));
        channels.RemoveAll(channel => channel.Frequency is < 1 or > LastMidsChannel);
        return channels;
    }

    private static List<ServerPresetChannel> Read(string path, Func<string, double> parse)
    {
        var channels = new List<ServerPresetChannel>();
        foreach (var line in File.ReadAllLines(path))
        {
            var text = line.Trim();
            if (text.Length == 0) continue;

            var parts = text.Split('|');
            try
            {
                channels.Add(new ServerPresetChannel
                    { Name = parts[0], Frequency = parse(parts.Length > 1 ? parts[1] : text) });
            }
            catch (Exception ex) when (ex is FormatException or OverflowException)
            {
                Logger.Info($"Not a preset: \"{text}\" in {path}");
            }
        }

        return channels;
    }

    [GeneratedRegex("[^a-zA-Z0-9]")]
    private static partial Regex NotAlphanumeric();
}
