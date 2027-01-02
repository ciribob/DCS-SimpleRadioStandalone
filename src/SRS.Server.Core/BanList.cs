using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using NLog;

namespace SRS.Server.Core;

/// <summary>The banned addresses, one per line in banned.txt.</summary>
internal sealed class BanList
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ConcurrentDictionary<IPAddress, byte> _banned = new();
    private readonly string _path;

    public BanList(string path)
    {
        _path = path;
    }

    public bool Contains(IPAddress address)
    {
        return _banned.ContainsKey(address);
    }

    public void Load()
    {
        try
        {
            _banned.Clear();
            if (!File.Exists(_path))
            {
                Logger.Info($"'{_path}' was not found or you don't have permission to read the file");
                return;
            }

            foreach (var line in File.ReadAllLines(_path))
                if (IPAddress.TryParse(line.Trim(), out var ip))
                {
                    Logger.Info($"Loaded Banned IP: {line}");
                    _banned[ip] = 0;
                }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Unable to read banned.txt");
        }
    }

    public void Add(IPAddress address)
    {
        _banned[address] = 0;
        File.AppendAllText(_path, (EndsWithinLine() ? "\r\n" : "") + address + "\r\n");
    }

    /// <summary>As after an edit by hand: the next address would become part of that line.</summary>
    private bool EndsWithinLine()
    {
        return File.Exists(_path) && File.ReadAllText(_path) is { Length: > 0 } text && text[^1] != '\n';
    }
}
