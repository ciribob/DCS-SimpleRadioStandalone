using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SRS.Settings.Files;

namespace SRS.Settings;

/// <summary>A server's settings, kept in its server.cfg.</summary>
public sealed class ServerSettingsStore : FileSettingsStore<ServerSettings>, IDisposable
{
    public const string DefaultFileName = "server.cfg";
    private const string ServerSection = "Server Settings";
    private const string VersionKey = "CONFIG_VERSION";

    public ServerSettingsStore(string path = DefaultFileName) : this(new SettingsFile(path, ServerSection, VersionKey))
    {
    }

    private ServerSettingsStore(SettingsFile file) : base(Prepare(file), ServerSettings.Map, new ServerSettings())
    {
        // with a blank key, sending a blank one would be enough to use the admin API
        if (string.IsNullOrWhiteSpace(Current.HttpServerApiKey))
            Update(s => s with { HttpServerApiKey = new ServerSettings().HttpServerApiKey });

        File.Flush();
    }

    /// <summary>Where the file is. Null if there is none.</summary>
    public string? Folder => File.FullPath == "" ? null : Path.GetDirectoryName(File.FullPath);

    /// <summary>Settings that are never saved, for a program that has its own.</summary>
    public static ServerSettingsStore InMemory()
    {
        return new ServerSettingsStore(SettingsFile.InMemory(ServerSection, VersionKey));
    }

    public void Dispose()
    {
        File.Dispose();
    }

    private static SettingsFile Prepare(SettingsFile file)
    {
        // very old versions called SERVER_PORT "port"
        file.Change(f =>
        {
            var port = f.Get(ServerSection, "port");
            if (!string.IsNullOrWhiteSpace(port)) f.Set(ServerSection, "SERVER_PORT", port);
            f.Remove(ServerSection, "port");
        });
        return file;
    }

    /// <summary>Everything in the file, as "name = value". People pass this on when they ask for help, so without secrets.</summary>
    public IEnumerable<string> Describe()
    {
        return File.Read(f => new[] { "General Settings", ServerSection, "External AWACS Mode Settings" }
            .SelectMany(f.Settings).Select(s => $"{s.Key} = {(IsSecret(s.Key) && s.Value.Length > 0 ? "***" : s.Value)}").ToList());
    }

    private static bool IsSecret(string key)
    {
        return key.EndsWith("_PASSWORD", StringComparison.OrdinalIgnoreCase) || key.EndsWith("_API_KEY", StringComparison.OrdinalIgnoreCase);
    }
}
