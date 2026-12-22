using System;
using System.Collections.Generic;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Files;

/// <summary>Settings kept in a .cfg file. Several stores can share one file.</summary>
public class FileSettingsStore<T> : ISettingsStore<T> where T : class
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private readonly object _lock = new();
    private readonly SettingsMap<T> _map;
    private volatile T _current;

    public FileSettingsStore(SettingsFile file, SettingsMap<T> map, T defaults)
    {
        File = file;
        _map = map;

        var problems = new List<string>();
        _current = file.Read(f => map.Load(f, defaults, problems));
        foreach (var problem in problems) Logger.Error($"{file.FullPath}: {problem}");

        file.Change(f => map.AddMissing(f, _current));
    }

    protected SettingsFile File { get; }

    public T Current => _current;

    public event Action<T, T> Changed;

    public void Update(Func<T, T> change)
    {
        T old, settings;
        lock (_lock)
        {
            old = _current;
            settings = change(old);
            if (settings.Equals(old)) return;

            File.Change(f => _map.SaveChanges(f, old, settings));
            _current = settings;
        }

        Changed?.Invoke(old, settings);
    }

    /// <summary>Saves now, rather than in a moment.</summary>
    public void Flush()
    {
        File.Flush();
    }
}