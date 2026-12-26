using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using NLog;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Settings;

namespace SRS.Server.Core;

/// <summary>The channels and External AWACS radios that a server sends to everyone. Each is read once, when first needed.</summary>
/// <param name="folder">The Presets folder. It doesn't have to exist.</param>
internal sealed class ServerPresets(string folder)
{
    private const string AWACSRadiosFile = "awacs-radios-custom.json";
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private static readonly JsonSerializerOptions Json = new()
    {
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        IncludeFields = true
    };

    private readonly Lazy<string> _channels = new(() => JsonSerializer.Serialize(ReadChannels(folder), Json));

    private readonly Lazy<string> _radios =
        new(() => JsonSerializer.Serialize(ReadAWACSRadios(Path.Combine(folder, AWACSRadiosFile)), Json));

    /// <summary>What clients are told: the settings, and the presets if they are on.</summary>
    public Dictionary<string, string> WithPresets(ServerSettings settings)
    {
        var told = ServerRules.RulesMap.ToDictionary(settings);
        told["SERVER_PRESETS"] = settings.PresetsEnabled ? _channels.Value : "{}";
        told["SERVER_EAM_RADIO_PRESET"] = settings.ExternalAWACSRadioPresetEnabled ? _radios.Value : "[]";
        return told;
    }

    private static Dictionary<string, List<ServerPresetChannel>> ReadChannels(string folder)
    {
        var presets = new Dictionary<string, List<ServerPresetChannel>>();
        try
        {
            if (!Directory.Exists(folder)) return presets;

            foreach (var (radio, path) in PresetFile.In(folder))
            {
                var mids = radio.Contains("mids");
                var channels = mids ? PresetFile.ReadMidsChannels(path) : PresetFile.ReadFrequencies(path);
                if (mids) channels.ForEach(channel => channel.Name += " | " + channel.Frequency);
                if (channels.Count > 0) presets[radio] = channels;
            }
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error loading Server Presets");
        }

        return presets;
    }

    private static List<AWACSRadioPreset> ReadAWACSRadios(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                Logger.Error($"Custom Radios file not found at {path}");
                return [];
            }

            var radios = JsonSerializer.Deserialize<List<AWACSRadioPreset>>(File.ReadAllText(path), Json);
            if (radios?.Count == Constants.MAX_RADIOS) return radios;

            Logger.Error(
                $"Custom Radios has {radios?.Count ?? 0} custom radios and needs exactly {Constants.MAX_RADIOS}");
        }
        catch (Exception ex)
        {
            Logger.Error($"Unable to parse custom radio file. Error: {ex.Message}");
        }

        return [];
    }
}
