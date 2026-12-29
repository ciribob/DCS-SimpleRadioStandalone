using System;
using System.Collections.Generic;
using System.Globalization;
using SRS.Settings.Files;

namespace SRS.Settings;

/// <summary>
///     What a server tells every client, with its defaults: the rules for all, and what else has always been sent.
///     Everything in here goes to everybody who connects. Passwords and the like belong in <see cref="ServerSettings" />.
/// </summary>
public record ServerRules
{
    private const string General = "General Settings";

    /// <summary>The names in server.cfg and on the network. They can't change without breaking both.</summary>
    public static readonly SettingsMap<ServerRules> RulesMap = CreateRulesMap();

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
    public bool ExternalAWACSRadioPresetEnabled { get; init; }
    public bool ExternalAWACSMode { get; init; }

    // --- exports and logs
    public bool ClientExportEnabled { get; init; }
    public bool LotATCExportEnabled { get; init; }
    public string LotATCExportAddress { get; init; } = "127.0.0.1";
    public int LotATCExportPort { get; init; } = 10712;
    public bool TransmissionLogEnabled { get; init; }

    /// <summary>Log files to keep; there's one a day.</summary>
    public int TransmissionLogRetention { get; init; } = 2;

    /// <summary>"248.22, 121.5" (MHz, always with a decimal point) as whole Hz: 256.001 * 1e6 is a little less than that.</summary>
    public static List<double> ParseFrequencies(string text)
    {
        var frequencies = new List<double>();
        foreach (var part in text.Split(','))
            if (double.TryParse(part.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var megahertz))
                frequencies.Add(Math.Round(megahertz * 1e+6));

        return frequencies;
    }

    private static SettingsMap<ServerRules> CreateRulesMap()
    {
        var m = new SettingsMap<ServerRules>();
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
        m.Bool(General, "SERVER_EAM_RADIO_PRESET_ENABLED", s => s.ExternalAWACSRadioPresetEnabled, (s, v) => s with { ExternalAWACSRadioPresetEnabled = v });
        m.Bool(General, "EXTERNAL_AWACS_MODE", s => s.ExternalAWACSMode, (s, v) => s with { ExternalAWACSMode = v });
        m.Bool(General, "CLIENT_EXPORT_ENABLED", s => s.ClientExportEnabled, (s, v) => s with { ClientExportEnabled = v });
        m.Bool(General, "LOTATC_EXPORT_ENABLED", s => s.LotATCExportEnabled, (s, v) => s with { LotATCExportEnabled = v });
        m.Text(General, "LOTATC_EXPORT_IP", s => s.LotATCExportAddress, (s, v) => s with { LotATCExportAddress = v });
        m.Int(General, "LOTATC_EXPORT_PORT", s => s.LotATCExportPort, (s, v) => s with { LotATCExportPort = v }, 1, 65535);
        m.Bool(General, "TRANSMISSION_LOG_ENABLED", s => s.TransmissionLogEnabled, (s, v) => s with { TransmissionLogEnabled = v });
        m.Int(General, "TRANSMISSION_LOG_RETENTION", s => s.TransmissionLogRetention, (s, v) => s with { TransmissionLogRetention = v });
        return m;
    }
}
