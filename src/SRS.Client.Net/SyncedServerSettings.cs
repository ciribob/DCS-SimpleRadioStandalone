using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NLog;
using SRS.Protocol.Player;
using SRS.Settings;

namespace SRS.Client.Net;

/// <summary>The settings of the server this client is connected to, as far as the server shares them.</summary>
public class SyncedServerSettings
{
    private static readonly JsonSerializerOptions PresetJson = new()
    {
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        IncludeFields = true
    };

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private volatile ServerRules _current = new();

    /// <summary>The server sent its settings.</summary>
    public event Action? Updated;

    /// <summary>Never null: the defaults until a server has sent its own, and for what an older one doesn't send.</summary>
    public ServerRules Current => _current;

    public List<double> GlobalFrequencies { get; private set; } = new();

    private Dictionary<string, List<ServerPresetChannel>> ServerPresetChannels { get; set; } = new();

    public List<AWACSRadioPreset> CustomEAMRadios { get; private set; } = new();

    public string? ServerVersion { get; set; }

    public List<ServerPresetChannel> GetPresetChannels(string radio)
    {
        foreach (var preset in ServerPresetChannels)
            if (radio.StartsWith(preset.Key))
                return preset.Value;

        return new List<ServerPresetChannel>();
    }

    /// <summary>For the next server, which may not send everything the last one did.</summary>
    internal void Reset()
    {
        _current = new ServerRules();
        GlobalFrequencies = new List<double>();
        ServerPresetChannels = new Dictionary<string, List<ServerPresetChannel>>();
        CustomEAMRadios = new List<AWACSRadioPreset>();
    }

    public void Decode(Dictionary<string, string> encoded)
    {
        _current = ServerRules.RulesMap.Apply(_current, encoded);

        if (encoded.ContainsKey("GLOBAL_LOBBY_FREQUENCIES"))
        {
            GlobalFrequencies = ServerRules.ParseFrequencies(_current.GlobalLobbyFrequencies);
            Logger.Debug($"Server Global Frequencies: {string.Join(", ", GlobalFrequencies)}");
        }

        if (encoded.TryGetValue("SERVER_PRESETS", out var channels))
            // without the nulls that a faulty server can send
            ServerPresetChannels = DecodeJson<Dictionary<string, List<ServerPresetChannel?>?>>(channels)
                .ToDictionary(radio => radio.Key, radio => (radio.Value ?? []).OfType<ServerPresetChannel>().ToList());

        if (encoded.TryGetValue("SERVER_EAM_RADIO_PRESET", out var json))
        {
            var radios = DecodeJson<List<AWACSRadioPreset>>(json);
            var valid = radios.Count == 11 && radios.TrueForAll(radio => radio != null) &&
                        radios[0].modulation is (Modulation.DISABLED or Modulation.INTERCOM);
            CustomEAMRadios = valid ? radios : new List<AWACSRadioPreset>();
        }

        Updated?.Invoke();
    }

    private static T DecodeJson<T>(string json) where T : new()
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, PresetJson) ?? new T();
        }
        catch (Exception)
        {
            return new T();
        }
    }
}