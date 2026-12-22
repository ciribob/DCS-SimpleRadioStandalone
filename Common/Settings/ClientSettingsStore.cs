using System;
using System.IO;
using System.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Files;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

/// <summary>The client's settings in global.cfg, and its profiles in the files next to it.</summary>
public sealed class ClientSettingsStore : FileSettingsStore<ClientSettings>, IDisposable
{
    // The client's windows and services still find their settings here. It goes when they're created with
    // dependency injection (plan phase 4); new code should be given the store.
    private static readonly Lazy<ClientSettingsStore> LazyInstance =
        new(() => new ClientSettingsStore(FolderFromCommandLine()), LazyThreadSafetyMode.ExecutionAndPublication);

    public ClientSettingsStore(string folder) : base(
        new SettingsFile(Path.Combine(folder, "global.cfg"), "Client Settings", "Version"),
        ClientSettings.Map, new ClientSettings())
    {
        Profiles = new ProfileStore(folder, this);
        Flush();
    }

    public static ClientSettingsStore Instance => LazyInstance.Value;

    public ProfileStore Profiles { get; }

    public void Dispose()
    {
        Profiles.Dispose();
        File.Dispose();
    }

    /// <summary>"-cfg=folder" keeps the settings elsewhere than in the current directory.</summary>
    private static string FolderFromCommandLine()
    {
        var folder = "";
        foreach (var arg in Environment.GetCommandLineArgs())
            if (arg.Trim().StartsWith("-cfg="))
                folder = arg.Trim().Replace("-cfg=", "").Trim();
        return folder;
    }
}