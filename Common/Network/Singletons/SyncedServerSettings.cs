using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Singletons;

public class SyncedServerSettings : ObservableSettingsStore<ServerSettingsKeys>
{
    private static readonly Dictionary<string, string> defaults = DefaultServerSettings.Defaults;

    private readonly ConcurrentDictionary<string, string> _settings;

    //cache of processed settings as bools to make lookup slightly quicker
    private readonly ConcurrentDictionary<string, bool> _settingsBool;
    private readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public SyncedServerSettings()
    {
        _settings = new ConcurrentDictionary<string, string>();
        _settingsBool = new ConcurrentDictionary<string, bool>();
    }

    public List<double> GlobalFrequencies
    { 
        get; 
        private set
        {
            field = value;
            Notify(ServerSettingsKeys.GLOBAL_LOBBY_FREQUENCIES, field);
        }
    } = new();

    private Dictionary<string, List<ServerPresetChannel>> ServerPresetChannels { get; set; } = new();
    
    public List<DCSRadioCustom> CustomEAMRadios { get; private set; } = new();

    public string ServerVersion { get; set; }

    // Node Limit of 0 means no retransmission
    public int RetransmitNodeLimit
    { 
        get;
        private set
        {
            field = value;
            Notify(ServerSettingsKeys.RETRANSMISSION_NODE_LIMIT, field);
        }
    }

    public static SyncedServerSettings Instance { get; } = new();

    public string GetSetting(ServerSettingsKeys key)
    {
        var setting = key.ToString();
        return _settings.GetOrAdd(setting, defaults.ContainsKey(setting) ? defaults[setting] : "");
    }

    public bool GetSettingAsBool(ServerSettingsKeys key)
    {
        var strKey = key.ToString();
        if (_settingsBool.TryGetValue(strKey, out var res)) return res;

        res = Convert.ToBoolean(GetSetting(key));
        _settingsBool[strKey] = res;
        return res;
    }

    public List<ServerPresetChannel> GetPresetChannels(string radio)
    {
        foreach (var radioPreset in ServerPresetChannels.Keys)
        {
            if (radio.StartsWith(radioPreset))
            {
                return ServerPresetChannels[radioPreset];
            }
        }
        return new List<ServerPresetChannel>();
    }

    public void Decode(Dictionary<string, string> encoded)
    {
        var anyChanged = false;
        foreach (var kvp in encoded)
        {
            if (!Enum.TryParse<ServerSettingsKeys>(kvp.Key, out var settingKey))
            {
                Logger.Warn($"Unknown setting key {kvp.Key}");
                continue;
            }

            var changed = true; // Must assume changed to handle insertions.
            var updatedValue = _settings.AddOrUpdate(kvp.Key, kvp.Value, (key, oldVal) =>
            {
                changed = !string.Equals(oldVal, kvp.Value, StringComparison.Ordinal);
                return kvp.Value;
            });

            if (!changed)
            {
                continue;
            }

            anyChanged = true;

            //cache will be refilled 
            _settingsBool.Clear();
            switch (settingKey)
            {
                case ServerSettingsKeys.GLOBAL_LOBBY_FREQUENCIES:
                    {
                        var freqStringList = kvp.Value.Split(',');

                        var newList = new List<double>();
                        foreach (var freq in freqStringList)
                            if (double.TryParse(freq.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var freqDouble))
                            {
                                freqDouble *= 1e+6; //convert to Hz from MHz
                                newList.Add(freqDouble);
                                Logger.Debug("Adding Server Global Frequency: " + freqDouble);
                            }

                        GlobalFrequencies = newList;
                    }
                    break;
                case ServerSettingsKeys.RETRANSMISSION_NODE_LIMIT:
                    {
                        if (!int.TryParse(kvp.Value, out var nodeLimit))
                            nodeLimit = 0;
                        else
                            RetransmitNodeLimit = nodeLimit;
                    }
                    break;
                case ServerSettingsKeys.SERVER_PRESETS:
                    {
                        try
                        {
                            ServerPresetChannels =
                                JsonSerializer.Deserialize<Dictionary<string, List<ServerPresetChannel>>>(kvp.Value, new JsonSerializerOptions()
                                {
                                    AllowTrailingCommas = true,
                                    PropertyNameCaseInsensitive = true,
                                    ReadCommentHandling = JsonCommentHandling.Skip,
                                    IncludeFields = true,
                                });
                        }
                        catch (Exception)
                        {
                            ServerPresetChannels = new Dictionary<string, List<ServerPresetChannel>>();
                        }
                    }
                    break;
                case ServerSettingsKeys.SERVER_EAM_RADIO_PRESET:
                    {
                        try
                        {
                            CustomEAMRadios = JsonSerializer.Deserialize<List<DCSRadioCustom>>(kvp.Value,
                                new JsonSerializerOptions()
                                {
                                    PropertyNameCaseInsensitive = true,
                                    IncludeFields = true,
                                });

                            if (CustomEAMRadios.Count != 11 || (CustomEAMRadios[0].modulation != Modulation.DISABLED && CustomEAMRadios[0].modulation != Modulation.INTERCOM))
                            {
                                //invalid config
                                CustomEAMRadios = new List<DCSRadioCustom>();
                            }
                        }
                        catch (Exception)
                        {
                            CustomEAMRadios = new List<DCSRadioCustom>();
                        }
                    }
                    break;
                default:
                    Notify(Enum.Parse<ServerSettingsKeys>(kvp.Key), updatedValue);
                    break;

            }
        }

        if (anyChanged)
        {
            EventBus.Instance.PublishOnBackgroundThreadAsync(new ServerSettingsUpdatedMessage(_settings));
        }
    }
}
