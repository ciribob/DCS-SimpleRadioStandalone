using System.Collections.Generic;
using System.Linq;
using SRS.Client.Core;
using SRS.Client.ViewModels;
using SRS.Client.WPF;
using SRS.Settings;

namespace SRS.Programs.Tests;

/// <summary>The client as the program makes it. The tests of this project take turns with it, so don't run them in parallel.</summary>
internal static class TestClient
{
    public static ClientSettingsStore Settings { get; } = new("");
    public static ISettingsStore<AppSettings> App { get; } = AppSettings.In(Settings);
    public static ClientSession Session { get; } = ClientFactory.Create(Settings).Session;

    /// <summary>The presets of each radio, starting with radio 1.</summary>
    public static IReadOnlyList<PresetChannelsViewModel> Presets { get; } =
        Session.Presets.Cast<PresetChannelsViewModel>().ToList();
}
