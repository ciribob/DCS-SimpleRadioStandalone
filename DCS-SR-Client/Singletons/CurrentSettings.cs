using System;
using SRS.Client.ViewModels;
using SRS.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;

/// <summary>The settings of this program, for its windows.</summary>
public static class CurrentSettings
{
    public static ClientSettingsStore Store { get; } = new(FolderFromCommandLine());

    public static ISettingsStore<AppSettings> App { get; } = AppSettings.In(Store);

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
