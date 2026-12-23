using SRS.Settings;
using SRS.Settings.Files;

namespace SRS.Client.ViewModels;

/// <summary>How the program with the windows behaves, and where its windows are. Also in global.cfg.</summary>
public sealed record AppSettings
{
    private const string Client = "Client Settings";
    private const string Position = "Position Settings";

    /// <summary>The names in global.cfg.</summary>
    public static readonly SettingsMap<AppSettings> Map = CreateMap();

    public bool MinimiseToTray { get; init; }
    public bool StartMinimised { get; init; }
    public bool RefocusDCS { get; init; }
    public bool RadioOverlayTaskbarHide { get; init; }
    public bool DarkMode { get; init; }
    public bool CheckForBetaUpdates { get; init; }
    public bool RequireAdmin { get; init; }

    /// <summary>Can only be turned on in the file.</summary>
    public bool AllowMultipleInstances { get; init; }

    public bool DisableWindowVisibilityCheck { get; init; }

    // --- windows
    public double ClientX { get; init; } = 200;
    public double ClientY { get; init; } = 200;
    public double AWACSX { get; init; } = 300;
    public double AWACSY { get; init; } = 300;
    public double RadioX { get; init; } = 300;
    public double RadioY { get; init; } = 300;
    public double RadioWidth { get; init; } = 122;
    public double RadioHeight { get; init; } = 270;
    public double RadioOpacity { get; init; } = 1;

    public static ISettingsStore<AppSettings> In(ClientSettingsStore store)
    {
        return store.Part(Map, new AppSettings());
    }

    private static SettingsMap<AppSettings> CreateMap()
    {
        var m = new SettingsMap<AppSettings>();

        m.Bool(Client, "MinimiseToTray", s => s.MinimiseToTray, (s, v) => s with { MinimiseToTray = v });
        m.Bool(Client, "StartMinimised", s => s.StartMinimised, (s, v) => s with { StartMinimised = v });
        m.Bool(Client, "RefocusDCS", s => s.RefocusDCS, (s, v) => s with { RefocusDCS = v });
        m.Bool(Client, "RadioOverlayTaskbarHide", s => s.RadioOverlayTaskbarHide,
            (s, v) => s with { RadioOverlayTaskbarHide = v });
        m.Bool(Client, "DarkMode", s => s.DarkMode, (s, v) => s with { DarkMode = v });
        m.Bool(Client, "CheckForBetaUpdates", s => s.CheckForBetaUpdates, (s, v) => s with { CheckForBetaUpdates = v });
        m.Bool(Client, "RequireAdmin", s => s.RequireAdmin, (s, v) => s with { RequireAdmin = v });
        m.Bool(Client, "AllowMultipleInstances", s => s.AllowMultipleInstances,
            (s, v) => s with { AllowMultipleInstances = v });
        m.Bool(Client, "DisableWindowVisibilityCheck", s => s.DisableWindowVisibilityCheck,
            (s, v) => s with { DisableWindowVisibilityCheck = v });

        m.Double(Position, "ClientX", s => s.ClientX, (s, v) => s with { ClientX = v });
        m.Double(Position, "ClientY", s => s.ClientY, (s, v) => s with { ClientY = v });
        m.Double(Position, "AwacsX", s => s.AWACSX, (s, v) => s with { AWACSX = v });
        m.Double(Position, "AwacsY", s => s.AWACSY, (s, v) => s with { AWACSY = v });
        m.Double(Position, "RadioX", s => s.RadioX, (s, v) => s with { RadioX = v });
        m.Double(Position, "RadioY", s => s.RadioY, (s, v) => s with { RadioY = v });
        m.Double(Position, "RadioWidth", s => s.RadioWidth, (s, v) => s with { RadioWidth = v });
        m.Double(Position, "RadioHeight", s => s.RadioHeight, (s, v) => s with { RadioHeight = v });
        m.Double(Position, "RadioOpacity", s => s.RadioOpacity, (s, v) => s with { RadioOpacity = v });
        return m;
    }
}
