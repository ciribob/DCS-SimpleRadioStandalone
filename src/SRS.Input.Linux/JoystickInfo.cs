using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SRS.Input.Linux;

/// <summary>What the kernel says about a joystick.</summary>
/// <param name="File">Its name in /dev/input, such as js0. That changes with the order in which devices are plugged in.</param>
/// <param name="Id">Stays the same, also in another USB port.</param>
/// <param name="Axes">What each axis is, in the order of the device.</param>
internal sealed record JoystickInfo(string File, Guid Id, string Name, IReadOnlyList<int> Axes)
{
    /// <param name="folder">/sys/class/input</param>
    public static IReadOnlyList<JoystickInfo> Find(string folder)
    {
        if (!Directory.Exists(folder)) return [];

        var found = Directory.EnumerateFileSystemEntries(folder, "js*").Select(path =>
        {
            var device = Path.Combine(path, "device");
            return (File: Path.GetFileName(path), Name: Read(device, "name"), Port: Read(device, "phys"),
                Serial: Read(device, "uniq"), Vendor: Hex(Read(device, "id/vendor")), Product: Hex(Read(device, "id/product")),
                Axes: AxesOf(Read(device, "capabilities/abs")));
        }).ToList();

        // two of the same are told apart by the port they are in
        return found.GroupBy(js => (js.Vendor, js.Product, js.Serial)).SelectMany(same => same
                .OrderBy(js => js.Port, StringComparer.Ordinal).ThenBy(js => js.File, StringComparer.Ordinal)
                .Select((js, i) => new JoystickInfo(js.File, IdOf(js.Vendor, js.Product, js.Serial, i),
                    js.Name == "" ? "Joystick" : js.Name, js.Axes)))
            .OrderBy(js => js.File, StringComparer.Ordinal).ToList();
    }

    /// <summary>Begins and ends like the product ids of DirectInput.</summary>
    private static Guid IdOf(ushort vendor, ushort product, string serial, int number)
    {
        ushort hash = 0;
        foreach (var letter in Encoding.UTF8.GetBytes(serial)) hash = (ushort)(hash * 31 + letter);
        return new Guid((product << 16) | vendor, (short)number, (short)hash, [0, 0, .. "PIDVID"u8]);
    }

    /// <summary>The kernel has them as bits, the lowest in the last word.</summary>
    private static List<int> AxesOf(string bits)
    {
        ulong.TryParse(bits.Split(' ')[^1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var axes);
        return Enumerable.Range(0, 64).Where(axis => (axes >> axis & 1) != 0).ToList();
    }

    private static ushort Hex(string number)
    {
        return ushort.TryParse(number, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var value) ? value : (ushort)0;
    }

    private static string Read(string device, string file)
    {
        try
        {
            return System.IO.File.ReadAllText(Path.Combine(device, file)).Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ""; // not every device has everything
        }
    }
}
