using System;
using System.Collections.Generic;
using System.Text.Json;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;

/// <summary>The settings of the server this client is connected to, as far as the server shares them.</summary>
public class SyncedServerSettings
{
    private static readonly Lazy<SyncedServerSettings> LazyInstance = new(() => new SyncedServerSettings());

    private static readonly JsonSerializerOptions PresetJson = new()
    {
        AllowTrailingCommas = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        IncludeFields = true
    };

    private readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private volatile ServerSettings _current = new();

    public static SyncedServerSettings Instance => LazyInstance.Value;

    /// <summary>Never null: the defaults until a server has sent its own, and for what an older one doesn't send.</summary>
    public ServerSettings Current => _current;

    public List<double> GlobalFrequencies { get; private set; } = new();

    private Dictionary<string, List<ServerPresetChannel>> ServerPresetChannels { get; set; } = new();

    public List<DCSRadioCustom> CustomEAMRadios { get; private set; } = new();

    public string ServerVersion { get; set; }

    public List<ServerPresetChannel> GetPresetChannels(string radio)
    {
        foreach (var preset in ServerPresetChannels)
            if (radio.StartsWith(preset.Key))
                return preset.Value;

        return new List<ServerPresetChannel>();
    }

    public void Decode(Dictionary<string, string> encoded)
    {
        _current = ServerSettings.Map.Apply(_current, encoded, ServerSettings.SentToClients);

        if (encoded.ContainsKey("GLOBAL_LOBBY_FREQUENCIES"))
        {
            GlobalFrequencies = ServerSettings.ParseFrequencies(_current.GlobalLobbyFrequencies);
            Logger.Debug($"Server Global Frequencies: {string.Join(", ", GlobalFrequencies)}");
        }

        if (encoded.TryGetValue("SERVER_PRESETS", out var channels))
            ServerPresetChannels = DecodeJson<Dictionary<string, List<ServerPresetChannel>>>(channels);

        if (encoded.TryGetValue("SERVER_EAM_RADIO_PRESET", out var json))
        {
            var radios = DecodeJson<List<DCSRadioCustom>>(json);
            var valid = radios.Count == 11 && radios[0].modulation is (Modulation.DISABLED or Modulation.INTERCOM);
            CustomEAMRadios = valid ? radios : new List<DCSRadioCustom>();
        }

        EventBus.Instance.PublishOnBackgroundThreadAsync(new ServerSettingsUpdatedMessage());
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