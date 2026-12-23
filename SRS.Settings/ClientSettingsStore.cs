using System;
using System.Collections.Generic;
using System.IO;
using SRS.Settings.Files;

namespace SRS.Settings;

/// <summary>The client's settings in global.cfg, and its profiles in the files next to it.</summary>
public sealed class ClientSettingsStore : FileSettingsStore<ClientSettings>, IDisposable
{
    private readonly Dictionary<Type, object> _parts = new();

    public ClientSettingsStore(string folder) : base(
        new SettingsFile(Path.Combine(folder, "global.cfg"), "Client Settings", "Version"),
        ClientSettings.Map, new ClientSettings())
    {
        Profiles = new ProfileStore(folder, this);
        Flush();
    }

    public ProfileStore Profiles { get; }

    /// <summary>
    ///     Settings in the same file that this library knows nothing about, such as those of a game or of the windows. Every
    ///     call with the same kind returns the same store.
    /// </summary>
    public ISettingsStore<T> Part<T>(SettingsMap<T> map, T defaults) where T : class
    {
        lock (_parts)
        {
            if (!_parts.TryGetValue(typeof(T), out var part))
                _parts[typeof(T)] = part = new FileSettingsStore<T>(File, map, defaults);
            return (ISettingsStore<T>)part;
        }
    }

    public void Dispose()
    {
        Profiles.Dispose();
        File.Dispose();
    }
}
