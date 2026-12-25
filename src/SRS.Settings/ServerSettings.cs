using SRS.Protocol;
using SRS.Settings.Files;

namespace SRS.Settings;

/// <summary>All settings of a server, with their defaults: the rules that clients are told, and what stays here.</summary>
public sealed record ServerSettings : ServerRules
{
    private const string Server = "Server Settings";
    private const string ExternalAWACS = "External AWACS Mode Settings";

    /// <summary>The names in server.cfg.</summary>
    public static readonly SettingsMap<ServerSettings> Map = CreateMap();

    // --- External AWACS mode
    public string ExternalAWACSBluePassword { get; init; } = "";
    public string ExternalAWACSRedPassword { get; init; } = "";

    // --- exports
    public string ClientExportFilePath { get; init; } = "clients-list.json";

    // --- the server itself
    public int Port { get; init; } = 5002;
    public string BindAddress { get; init; } = "0.0.0.0";
    public bool UpnpEnabled { get; init; } = true;
    public bool CheckForBetaUpdates { get; init; }

    /// <summary>Turns off the check that a client's voice comes from the address it's connected from.</summary>
    public bool VoiceFromOtherAddressesAllowed { get; init; }

    public bool HttpServerEnabled { get; init; }
    public string HttpServerAddress { get; init; } = "localhost";
    public int HttpServerPort { get; init; } = 8080;

    /// <summary>Random unless set, so that a server whose owner never set one isn't open to everybody.</summary>
    public string HttpServerApiKey { get; init; } = ShortGuid.NewGuid();

    private static SettingsMap<ServerSettings> CreateMap()
    {
        var m = new SettingsMap<ServerSettings>();
        m.Include(RulesMap);

        m.Int(Server, "SERVER_PORT", s => s.Port, (s, v) => s with { Port = v }, 1, 65535);
        m.Text(Server, "SERVER_IP", s => s.BindAddress, (s, v) => s with { BindAddress = v });
        m.Bool(Server, "UPNP_ENABLED", s => s.UpnpEnabled, (s, v) => s with { UpnpEnabled = v });
        m.Bool(Server, "ALLOW_VOICE_FROM_OTHER_IPS", s => s.VoiceFromOtherAddressesAllowed, (s, v) => s with { VoiceFromOtherAddressesAllowed = v });
        m.Bool(Server, "CHECK_FOR_BETA_UPDATES", s => s.CheckForBetaUpdates, (s, v) => s with { CheckForBetaUpdates = v });
        m.Text(Server, "CLIENT_EXPORT_FILE_PATH", s => s.ClientExportFilePath, (s, v) => s with { ClientExportFilePath = v });
        m.Bool(Server, "HTTP_SERVER_ENABLED", s => s.HttpServerEnabled, (s, v) => s with { HttpServerEnabled = v });
        m.Text(Server, "HTTP_SERVER_ADDRESS", s => s.HttpServerAddress, (s, v) => s with { HttpServerAddress = v });
        m.Int(Server, "HTTP_SERVER_PORT", s => s.HttpServerPort, (s, v) => s with { HttpServerPort = v }, 1, 65535);
        m.Text(Server, "HTTP_SERVER_API_KEY", s => s.HttpServerApiKey, (s, v) => s with { HttpServerApiKey = v });

        m.Text(ExternalAWACS, "EXTERNAL_AWACS_MODE_BLUE_PASSWORD", s => s.ExternalAWACSBluePassword, (s, v) => s with { ExternalAWACSBluePassword = v });
        m.Text(ExternalAWACS, "EXTERNAL_AWACS_MODE_RED_PASSWORD", s => s.ExternalAWACSRedPassword, (s, v) => s with { ExternalAWACSRedPassword = v });
        return m;
    }
}
