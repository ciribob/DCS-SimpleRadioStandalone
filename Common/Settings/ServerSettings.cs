using System.Collections.Generic;
using System.Globalization;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Files;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

/// <summary>
///     The server's settings, with their defaults. Clients have one too, holding what the server sent them
///     (SyncedServerSettings.Current).
/// </summary>
public sealed record ServerSettings
{
    private const string General = "General Settings";
    private const string Server = "Server Settings";
    private const string ExternalAwacs = "External AWACS Mode Settings";

    /// <summary>
    ///     Sent to every client, with defaults filled in. Never add passwords, the API key or anything else that
    ///     isn't for everyone who connects.
    /// </summary>
    public static readonly IReadOnlySet<string> SentToClients = new HashSet<string>
    {
        "ALLOW_INSTRUCTOR_MODE", "ALLOW_RADIO_ENCRYPTION", "CLIENT_EXPORT_ENABLED", "COALITION_AUDIO_SECURITY",
        "DISTANCE_ENABLED", "EXTERNAL_AWACS_MODE", "GLOBAL_LOBBY_FREQUENCIES", "IRL_RADIO_RX_INTERFERENCE",
        "IRL_RADIO_TX", "LOS_ENABLED", "LOTATC_EXPORT_ENABLED", "LOTATC_EXPORT_IP", "LOTATC_EXPORT_PORT",
        "RADIO_EFFECT_OVERRIDE", "RADIO_EXPANSION", "RETRANSMISSION_NODE_LIMIT", "SERVER_EAM_RADIO_PRESET_ENABLED",
        "SERVER_PRESETS_ENABLED", "SHOW_TRANSMITTER_NAME", "SHOW_TUNED_COUNT", "SPECTATORS_AUDIO_DISABLED",
        "STRICT_RADIO_ENCRYPTION", "TEST_FREQUENCIES", "TRANSMISSION_LOG_ENABLED", "TRANSMISSION_LOG_RETENTION"
    };

    /// <summary>The names in server.cfg and on the network. They can't change without breaking both.</summary>
    public static readonly SettingsMap<ServerSettings> Map = CreateMap();

    // --- who can hear whom
    public bool CoalitionAudioSecurity { get; init; }
    public bool SpectatorsAudioDisabled { get; init; }
    public bool LineOfSightEnabled { get; init; }
    public bool DistanceLimitEnabled { get; init; }
    public bool RealisticRadioTx { get; init; }
    public bool RealisticRadioRxInterference { get; init; }
    public bool RadioEncryptionAllowed { get; init; } = true;
    public bool StrictRadioEncryption { get; init; }

    /// <summary>How many times a transmission can be retransmitted; 0 turns retransmission off.</summary>
    public int RetransmissionNodeLimit { get; init; }

    /// <summary>In MHz, separated by commas. Whoever transmits on one hears themselves back.</summary>
    public string TestFrequencies { get; init; } = "247.2,120.3";

    /// <summary>In MHz, separated by commas. Both coalitions hear each other on these.</summary>
    public string GlobalLobbyFrequencies { get; init; } = "248.22";

    // --- what clients can do and see
    public bool RadioExpansion { get; init; }
    public bool RadioEffectOverride { get; init; }
    public bool ShowTunedCount { get; init; } = true;
    public bool ShowTransmitterName { get; init; }
    public bool InstructorModeAllowed { get; init; }
    public bool PresetsEnabled { get; init; }
    public bool ExternalAwacsRadioPresetEnabled { get; init; }

    public bool ExternalAwacsMode { get; init; }
    public string ExternalAwacsBluePassword { get; init; } = "";
    public string ExternalAwacsRedPassword { get; init; } = "";

    // --- exports and logs
    public bool ClientExportEnabled { get; init; }
    public string ClientExportFilePath { get; init; } = "clients-list.json";
    public bool LotATCExportEnabled { get; init; }
    public string LotATCExportAddress { get; init; } = "127.0.0.1";
    public int LotATCExportPort { get; init; } = 10712;
    public bool TransmissionLogEnabled { get; init; }

    /// <summary>Log files to keep; there's one a day.</summary>
    public int TransmissionLogRetention { get; init; } = 2;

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

    /// <summary>"248.22, 121.5" (MHz, always with a decimal point) as Hz.</summary>
    public static List<double> ParseFrequencies(string text)
    {
        var frequencies = new List<double>();
        foreach (var part in text.Split(','))
            if (double.TryParse(part.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var megahertz))
                frequencies.Add(megahertz * 1e+6);

        return frequencies;
    }

    private static SettingsMap<ServerSettings> CreateMap()
    {
        var m = new SettingsMap<ServerSettings>();

        m.Bool(General, "COALITION_AUDIO_SECURITY", s => s.CoalitionAudioSecurity, (s, v) => s with { CoalitionAudioSecurity = v });
        m.Bool(General, "SPECTATORS_AUDIO_DISABLED", s => s.SpectatorsAudioDisabled, (s, v) => s with { SpectatorsAudioDisabled = v });
        m.Bool(General, "LOS_ENABLED", s => s.LineOfSightEnabled, (s, v) => s with { LineOfSightEnabled = v });
        m.Bool(General, "DISTANCE_ENABLED", s => s.DistanceLimitEnabled, (s, v) => s with { DistanceLimitEnabled = v });
        m.Bool(General, "IRL_RADIO_TX", s => s.RealisticRadioTx, (s, v) => s with { RealisticRadioTx = v });
        m.Bool(General, "IRL_RADIO_RX_INTERFERENCE", s => s.RealisticRadioRxInterference, (s, v) => s with { RealisticRadioRxInterference = v });
        m.Bool(General, "ALLOW_RADIO_ENCRYPTION", s => s.RadioEncryptionAllowed, (s, v) => s with { RadioEncryptionAllowed = v });
        m.Bool(General, "STRICT_RADIO_ENCRYPTION", s => s.StrictRadioEncryption, (s, v) => s with { StrictRadioEncryption = v });
        m.Int(General, "RETRANSMISSION_NODE_LIMIT", s => s.RetransmissionNodeLimit, (s, v) => s with { RetransmissionNodeLimit = v });
        m.Text(General, "TEST_FREQUENCIES", s => s.TestFrequencies, (s, v) => s with { TestFrequencies = v });
        m.Text(General, "GLOBAL_LOBBY_FREQUENCIES", s => s.GlobalLobbyFrequencies, (s, v) => s with { GlobalLobbyFrequencies = v });
        m.Bool(General, "RADIO_EXPANSION", s => s.RadioExpansion, (s, v) => s with { RadioExpansion = v });
        m.Bool(General, "RADIO_EFFECT_OVERRIDE", s => s.RadioEffectOverride, (s, v) => s with { RadioEffectOverride = v });
        m.Bool(General, "SHOW_TUNED_COUNT", s => s.ShowTunedCount, (s, v) => s with { ShowTunedCount = v });
        m.Bool(General, "SHOW_TRANSMITTER_NAME", s => s.ShowTransmitterName, (s, v) => s with { ShowTransmitterName = v });
        m.Bool(General, "ALLOW_INSTRUCTOR_MODE", s => s.InstructorModeAllowed, (s, v) => s with { InstructorModeAllowed = v });
        m.Bool(General, "SERVER_PRESETS_ENABLED", s => s.PresetsEnabled, (s, v) => s with { PresetsEnabled = v });
        m.Bool(General, "SERVER_EAM_RADIO_PRESET_ENABLED", s => s.ExternalAwacsRadioPresetEnabled, (s, v) => s with { ExternalAwacsRadioPresetEnabled = v });
        m.Bool(General, "EXTERNAL_AWACS_MODE", s => s.ExternalAwacsMode, (s, v) => s with { ExternalAwacsMode = v });
        m.Bool(General, "CLIENT_EXPORT_ENABLED", s => s.ClientExportEnabled, (s, v) => s with { ClientExportEnabled = v });
        m.Bool(General, "LOTATC_EXPORT_ENABLED", s => s.LotATCExportEnabled, (s, v) => s with { LotATCExportEnabled = v });
        m.Text(General, "LOTATC_EXPORT_IP", s => s.LotATCExportAddress, (s, v) => s with { LotATCExportAddress = v });
        m.Int(General, "LOTATC_EXPORT_PORT", s => s.LotATCExportPort, (s, v) => s with { LotATCExportPort = v }, 1, 65535);
        m.Bool(General, "TRANSMISSION_LOG_ENABLED", s => s.TransmissionLogEnabled, (s, v) => s with { TransmissionLogEnabled = v });
        m.Int(General, "TRANSMISSION_LOG_RETENTION", s => s.TransmissionLogRetention, (s, v) => s with { TransmissionLogRetention = v });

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

        m.Text(ExternalAwacs, "EXTERNAL_AWACS_MODE_BLUE_PASSWORD", s => s.ExternalAwacsBluePassword, (s, v) => s with { ExternalAwacsBluePassword = v });
        m.Text(ExternalAwacs, "EXTERNAL_AWACS_MODE_RED_PASSWORD", s => s.ExternalAwacsRedPassword, (s, v) => s with { ExternalAwacsRedPassword = v });
        return m;
    }
}
