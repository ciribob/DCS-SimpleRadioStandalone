using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Settings.Favourites;

/// <summary>One line for each server: name,address,default,password.</summary>
/// <param name="folder">Where FavouriteServers.csv is.</param>
public sealed class CsvFavouriteServerStore(string folder)
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly string _file = Path.Combine(folder, "FavouriteServers.csv");

    /// <summary>Throws if there are some, but they can't be read.</summary>
    public IEnumerable<ServerAddress> LoadFromStore()
    {
        if (!File.Exists(_file)) return [];

        var addresses = new List<ServerAddress>();
        var number = 0;
        foreach (var line in File.ReadAllLines(_file))
        {
            number++;
            if (Parse(line) is { } address) addresses.Add(address);
            else Logger.Error($"Not a favourite server: line {number} of {_file}");
        }

        return addresses;
    }

    public bool SaveToStore(IEnumerable<ServerAddress> addresses)
    {
        try
        {
            var text = new StringBuilder();
            foreach (var address in addresses)
                text.AppendLine($"{address.Name},{address.Address},{address.IsDefault},{address.EAMCoalitionPassword}");
            File.WriteAllText(_file, text.ToString(), new UTF8Encoding(false, true));
            return true;
        }
        catch (Exception exception)
        {
            Logger.Error(exception, "Failed to save favourite servers");
            return false;
        }
    }

    /// <summary>
    ///     Names and passwords can have commas, and are written as they are. The address can't, so the first true or
    ///     false after two values shows where everything is.
    /// </summary>
    private static ServerAddress Parse(string line)
    {
        var parts = line.Split(',');
        for (var i = 2; i < parts.Length; i++)
        {
            if (!bool.TryParse(parts[i], out var isDefault)) continue;

            var password = string.Join(',', parts.Skip(i + 1));
            return new ServerAddress(string.Join(',', parts.Take(i - 1)), parts[i - 1],
                string.IsNullOrWhiteSpace(password) ? null : password, isDefault);
        }

        return null;
    }
}