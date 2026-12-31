using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Input;
using NLog;
using SharpConfig;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

public class ProfileSettingsStore : ObservableSettingsStore<ProfileSettingsKeys>
{
    public const int CurrentVersion = 1;
    private const string LegacyAmbientVolumeKey = "AmbientCockpitNoiseEffectVolume";

    private readonly Lock _lock = new();

    public static readonly Dictionary<string, string> DefaultSettingsProfileSettings = new()
    {
        { ProfileSettingsKeys.Version.ToString(), "0" },
        { ProfileSettingsKeys.RadioEffectsRatio.ToString(), "1.0" },
        { ProfileSettingsKeys.RadioEffectsClipping.ToString(), "false" },

        { ProfileSettingsKeys.RadioEncryptionEffects.ToString(), "true" },
        { ProfileSettingsKeys.NATOTone.ToString(), "true" },
        { ProfileSettingsKeys.HAVEQUICKTone.ToString(), "true" },

        { ProfileSettingsKeys.RadioRxEffects_Start.ToString(), "true" },
        { ProfileSettingsKeys.RadioRxEffects_End.ToString(), "true" },

        {
            ProfileSettingsKeys.RadioTransmissionStartSelection.ToString(),
            CachedAudioEffect.AudioEffectTypes.RADIO_TRANS_START + ".wav"
        },
        {
            ProfileSettingsKeys.RadioTransmissionEndSelection.ToString(),
            CachedAudioEffect.AudioEffectTypes.RADIO_TRANS_END + ".wav"
        },


        { ProfileSettingsKeys.RadioTxEffects_Start.ToString(), "true" },
        { ProfileSettingsKeys.RadioTxEffects_End.ToString(), "true" },
        { ProfileSettingsKeys.MIDSRadioEffect.ToString(), "true" },

        { ProfileSettingsKeys.AutoSelectPresetChannel.ToString(), "true" },

        { ProfileSettingsKeys.AlwaysAllowHotasControls.ToString(), "false" },
        { ProfileSettingsKeys.AllowDCSPTT.ToString(), "true" },
        { ProfileSettingsKeys.RadioSwitchIsPTT.ToString(), "false" },
        { ProfileSettingsKeys.RadioSwitchIsPTTOnlyWhenValid.ToString(), "false" },
        { ProfileSettingsKeys.AlwaysAllowTransponderOverlay.ToString(), "false" },

        { ProfileSettingsKeys.PTTReleaseDelay.ToString(), "0" },
        { ProfileSettingsKeys.PTTStartDelay.ToString(), "0" },

        { ProfileSettingsKeys.RadioBackgroundNoiseEffect.ToString(), "true" },

        { ProfileSettingsKeys.NATOToneVolume.ToString(), "1.2" },
        { ProfileSettingsKeys.HQToneVolume.ToString(), "0.3" },

        { ProfileSettingsKeys.NoiseGainDB.ToString(), "0" },
        { ProfileSettingsKeys.PerRadioModelEffects.ToString(), "true" },

        { ProfileSettingsKeys.AMCollisionVolume.ToString(), "1.0" },

        { ProfileSettingsKeys.RotaryStyleIncrement.ToString(), "false" },

        { ProfileSettingsKeys.AmbientCockpitNoiseEffect.ToString(), "true" },
        { ProfileSettingsKeys.AmbientCockpitNoiseEffectGainDb.ToString(), "0" },
        { ProfileSettingsKeys.AmbientCockpitIntercomNoiseEffect.ToString(), "false" },
        { ProfileSettingsKeys.DisableExpansionRadios.ToString(), "false" },

        //server-only
        //client-only
        //both
        {
            ProfileSettingsKeys.ServerPresetSelection.ToString(),
            nameof(ServerPresetConfiguration.USE_CLIENT_AND_SERVER_IF_SET)
        },  
        { ProfileSettingsKeys.AllowServerEAMRadioPreset.ToString(), "true" },
        { ProfileSettingsKeys.InstructorMode.ToString(), "false" },
        { ProfileSettingsKeys.Radio1Channel.ToString(), "0" },
        { ProfileSettingsKeys.Radio2Channel.ToString(), "0" },
        { ProfileSettingsKeys.Radio3Channel.ToString(), "0" },
        { ProfileSettingsKeys.Radio4Channel.ToString(), "0" },
        { ProfileSettingsKeys.Radio5Channel.ToString(), "0" },
        { ProfileSettingsKeys.Radio6Channel.ToString(), "0" },
        { ProfileSettingsKeys.Radio7Channel.ToString(), "0" },
        { ProfileSettingsKeys.Radio8Channel.ToString(), "0" },
        { ProfileSettingsKeys.Radio9Channel.ToString(), "0" },
        { ProfileSettingsKeys.Radio10Channel.ToString(), "0" },
        { ProfileSettingsKeys.IntercomChannel.ToString(), "0" },
    };

    public static readonly List<string> ServerPresetSettings;

    private readonly GlobalSettingsStore _globalSettings;

    //cache all the settings in their correct types for speed
    //fixes issue where we access settings a lot and have issues
    private readonly ConcurrentDictionary<string, object> _settingsCache = new();

    private readonly Dictionary<string, Configuration> InputConfigs = new();
    private readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private string _currentProfileName = "default";
    static ProfileSettingsStore()
    {
        ServerPresetSettings = new List<string>();
        foreach (var setting in Enum.GetNames(typeof(ServerPresetConfiguration))) ServerPresetSettings.Add(setting);
    }

    public ProfileSettingsStore(GlobalSettingsStore globalSettingsStore)
    {
        _globalSettings = globalSettingsStore;
        Path = GlobalSettingsStore.Path;

        var profiles = GetProfiles();
        foreach (var profile in profiles)
        {
            var profileFile = GetProfileCfgFileName(profile);
            Configuration _configuration = null;
            try
            {
                var count = 0;
                while (GlobalSettingsStore.IsFileLocked(new FileInfo(Path + profileFile)) &&
                       count < 10)
                {
                    Thread.Sleep(200);
                    count++;
                }

                _configuration = Configuration.LoadFromFile(Path + profileFile);
                InputConfigs[profileFile] = _configuration;

                var inputProfile = new Dictionary<InputBinding, InputDevice>();
                InputProfiles[GetProfileName(profile)] = inputProfile;

                foreach (InputBinding bind in Enum.GetValues(typeof(InputBinding)))
                {
                    var device = GetControlSetting(bind, _configuration);

                    if (device != null) inputProfile[bind] = device;
                }

                _configuration.SaveToFile(Path + profileFile, new UTF8Encoding(false, true));
                UpgradeProfileSettings(profileFile, _configuration);
            }
            catch (FileNotFoundException)
            {
                Logger.Info(
                    $"Did not find input config file at path {profile}, initialising with default config");
            }
            catch (ParserException)
            {
                Logger.Info(
                    "Error with input config - creating a new default ");
            }

            if (_configuration == null)
            {
                _configuration = new Configuration();
                var inputProfile = new Dictionary<InputBinding, InputDevice>();
                InputProfiles[GetProfileName(profile)] = inputProfile;
                InputConfigs[profileFile] = _configuration;
                SetProfileVersion(_configuration, CurrentVersion);
                _configuration.SaveToFile(Path + profileFile, new UTF8Encoding(false, true));
            }
        }

        //add default
        if (!InputProfiles.ContainsKey(GetProfileName("default")))
        {
            var defaultProfileFile = GetProfileCfgFileName("default");
            var configuration = new Configuration();
            InputConfigs[defaultProfileFile] = configuration;

            var inputProfile = new Dictionary<InputBinding, InputDevice>();
            InputProfiles[GetProfileName("default")] = inputProfile;

            SetProfileVersion(configuration, CurrentVersion);
            configuration.SaveToFile(Path + defaultProfileFile, new UTF8Encoding(false, true));
        }
    }

    private void UpgradeProfileSettings(string profileFile, Configuration configuration)
    {
        var initialVersion = GetProfileVersion(configuration);
        var loadedVersion = initialVersion;

        if (loadedVersion == 0)
        {
            MigrateAmbientVolumeSetting(configuration);
            SetProfileVersion(configuration, 1);
            loadedVersion = 1;
        }

        if (loadedVersion != initialVersion)
            configuration.SaveToFile(Path + profileFile, new UTF8Encoding(false, true));
    }

    private void MigrateAmbientVolumeSetting(Configuration configuration)
    {
        if (!configuration.Contains("Client Settings"))
            return;

        var section = configuration["Client Settings"];
        if (!section.Contains(LegacyAmbientVolumeKey))
            return;

        var oldSetting = section[LegacyAmbientVolumeKey];
        var gainDb = 0f;
        if (!float.TryParse(oldSetting.RawValue, NumberStyles.Float, CultureInfo.InvariantCulture,
                out var oldLinear) || !float.IsFinite(oldLinear))
        {
            Logger.Warn(
                $"Profile ambient volume setting \"{oldSetting.RawValue}\" is invalid; migrating to {gainDb} dB");
        }
        else
        {
            gainDb = LegacyAmbientVolumeToGainDb(oldLinear);
        }

        var newKey = ProfileSettingsKeys.AmbientCockpitNoiseEffectGainDb.ToString();
        if (section.Contains(newKey))
            section[newKey].FloatValue = gainDb;
        else
            section.Add(new SharpConfig.Setting(newKey, gainDb));

        section.Remove(oldSetting);
    }

    internal static float LegacyAmbientVolumeToGainDb(float linearVolume)
    {
        if (!float.IsFinite(linearVolume))
            return 0f;
        if (linearVolume <= 0f)
            return Ambient.MinUserGainDb;

        return Math.Clamp((float)(20d * Math.Log10(linearVolume)),
            Ambient.MinUserGainDb,
            Ambient.MaxUserGainDb);
    }

    private static int GetProfileVersion(Configuration configuration)
    {
        if (!configuration.Contains("Client Settings"))
            return 0;

        var section = configuration["Client Settings"];
        var versionKey = ProfileSettingsKeys.Version.ToString();
        if (!section.Contains(versionKey))
            return 0;

        return int.TryParse(section[versionKey].RawValue, NumberStyles.Integer, CultureInfo.InvariantCulture,
            out var version)
            ? version
            : 0;
    }

    private static void SetProfileVersion(Configuration configuration, int version)
    {
        if (!configuration.Contains("Client Settings"))
            configuration.Add("Client Settings");

        var section = configuration["Client Settings"];
        var versionKey = ProfileSettingsKeys.Version.ToString();
        if (section.Contains(versionKey))
            section[versionKey].IntValue = version;
        else
            section.Add(new SharpConfig.Setting(versionKey, version));
    }

    public string CurrentProfileName
    {
        get => _currentProfileName;
        set
        {
            var changed = _currentProfileName != value;
            _settingsCache.Clear();
            _currentProfileName = value;
            if (changed) NotifyAll();

            //TODO check if this is needed
            //EventBus.Instance.PublishOnUIThreadAsync(new ProfileChangedMessage());
        }
    }

    /// <summary>
    ///     Another profile has other values for everything, and those who use them keep a copy.
    /// </summary>
    private void NotifyAll()
    {
        foreach (var (name, defaultValue) in DefaultSettingsProfileSettings)
        {
            var key = Enum.Parse<ProfileSettingsKeys>(name);
            if (key == ProfileSettingsKeys.Version)
                Notify(key, GetClientSettingInt(key));
            else if (bool.TryParse(defaultValue, out _))
                Notify(key, GetClientSettingBool(key));
            else if (float.TryParse(defaultValue, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                Notify(key, GetClientSettingFloat(key));
            else
                Notify(key, GetClientSettingString(key));
        }
    }

    public string Path { get; }


    public List<string> ProfileNames => new(InputProfiles.Keys);
    public Dictionary<string, Dictionary<InputBinding, InputDevice>> InputProfiles { get; set; } = new();

    public Dictionary<InputBinding, InputDevice> GetCurrentInputProfile()
    {
        return InputProfiles[GetProfileName(CurrentProfileName)];
    }

    public Configuration GetCurrentProfile()
    {
        return InputConfigs[GetProfileCfgFileName(CurrentProfileName)];
    }

    public List<string> GetProfiles()
    {
        var profiles = _globalSettings.GetClientSetting(GlobalSettingsKeys.SettingsProfiles).StringValueArray;

        if (profiles == null || profiles.Length == 0 || !profiles.Contains("default"))
        {
            profiles = new[] { "default" };
            _globalSettings.SetClientSetting(GlobalSettingsKeys.SettingsProfiles, profiles);
        }

        return new List<string>(profiles);
    }

    public void AddNewProfile(string profileName)
    {
        var profiles = InputProfiles.Keys.ToList();
        profiles.Add(profileName);

        _globalSettings.SetClientSetting(GlobalSettingsKeys.SettingsProfiles, profiles.ToArray());

        var configuration = new Configuration();
        SetProfileVersion(configuration, CurrentVersion);
        InputConfigs[GetProfileCfgFileName(profileName)] = configuration;

        var inputProfile = new Dictionary<InputBinding, InputDevice>();
        InputProfiles[GetProfileName(profileName)] = inputProfile;
    }

    private string GetProfileCfgFileName(string prof)
    {
        if (prof.Contains(".cfg")) return prof;

        return prof + ".cfg";
    }

    private string GetProfileName(string cfg)
    {
        if (cfg.Contains(".cfg")) return cfg.Replace(".cfg", "");

        return cfg;
    }

    public InputDevice GetControlSetting(InputBinding key, Configuration configuration)
    {
        if (!configuration.Contains(key.ToString())) return null;

        try
        {
            var device = new InputDevice();
            device.DeviceName = configuration[key.ToString()]["name"].StringValue;

            device.Button = configuration[key.ToString()]["button"].IntValue;
            device.InstanceGuid =
                Guid.Parse(configuration[key.ToString()]["guid"].RawValue);
            device.InputBind = key;

            device.ButtonValue = configuration[key.ToString()]["value"].IntValue;

            return device;
        }
        catch (Exception e)
        {
            Logger.Error(e, "Error reading input device saved settings ");
        }


        return null;
    }

    public void SetControlSetting(InputDevice device)
    {
        RemoveControlSetting(device.InputBind);

        var configuration = GetCurrentProfile();

        configuration.Add(new Section(device.InputBind.ToString()));

        //create the sections
        var section = configuration[device.InputBind.ToString()];

        section.Add(new SharpConfig.Setting("name", device.DeviceName.Replace("\0", "")));
        section.Add(new SharpConfig.Setting("button", device.Button));
        section.Add(new SharpConfig.Setting("value", device.ButtonValue));
        section.Add(new SharpConfig.Setting("guid", device.InstanceGuid.ToString()));

        var inputDevices = GetCurrentInputProfile();

        inputDevices[device.InputBind] = device;

        Save();
    }

    public void RemoveControlSetting(InputBinding binding)
    {
        var configuration = GetCurrentProfile();

        if (configuration.Contains(binding.ToString())) configuration.Remove(binding.ToString());

        var inputDevices = GetCurrentInputProfile();
        inputDevices.Remove(binding);

        Save();
    }

    private SharpConfig.Setting GetSetting(string section, string setting)
    {
        var _configuration = GetCurrentProfile();


        if (!_configuration.Contains(section)) _configuration.Add(section);

        if (!_configuration[section].Contains(setting))
        {
            var defaultValue = "";
            if (!DefaultSettingsProfileSettings.TryGetValue(setting, out defaultValue))
            {
                Logger.Warn("Setting {0} not found in default settings, creating with empty value", setting);
            }

            //save
            _configuration[section]
                .Add(new SharpConfig.Setting(setting, defaultValue));

            Save();
        }

        return _configuration[section][setting];
    }

    public bool GetClientSettingBool(ProfileSettingsKeys key)
    {
        if (_settingsCache.TryGetValue(key.ToString(), out var val)) return (bool)val;

        var setting = GetSetting("Client Settings", key.ToString()).GetValueOrDefault(false);
        _settingsCache[key.ToString()] = setting;

        return setting;
    }

    public int GetClientSettingInt(ProfileSettingsKeys key)
    {
        if (_settingsCache.TryGetValue(key.ToString(), out var val))
        {
            if (val == null) return 0;
            return (int)val;
        }

        var setting = GetSetting("Client Settings", key.ToString());
        if (string.IsNullOrEmpty(setting.RawValue))
            return 0;

        var intValue = setting.IntValue;
        _settingsCache[key.ToString()] = intValue;

        return intValue;
    }

    public float GetClientSettingFloat(ProfileSettingsKeys key)
    {
        if (_settingsCache.TryGetValue(key.ToString(), out var val))
        {
            if (val == null) return 0f;
            return (float)val;
        }

        var setting = GetSetting("Client Settings", key.ToString()).GetValueOrDefault(0f);
        _settingsCache[key.ToString()] = setting;
        

        return setting;
    }

    public string GetClientSettingString(ProfileSettingsKeys key)
    {
        if (_settingsCache.TryGetValue(key.ToString(), out var val)) return (string)val;

        var setting = GetSetting("Client Settings", key.ToString()).RawValue;

        _settingsCache[key.ToString()] = setting;

        return setting;
    }


    public void SetClientSettingBool(ProfileSettingsKeys key, bool value)
    {
        SetSetting("Client Settings", key.ToString(), value);

        _settingsCache.TryRemove(key.ToString(), out var res);
        Notify(key, value);
    }

    public void SetClientSettingInt(ProfileSettingsKeys key, int value)
    {
        SetSetting("Client Settings", key.ToString(), value);

        _settingsCache.TryRemove(key.ToString(), out var res);
        Notify(key, value);
    }

    public void SetClientSettingFloat(ProfileSettingsKeys key, float value)
    {
        SetSetting("Client Settings", key.ToString(), value);

        _settingsCache.TryRemove(key.ToString(), out var res);
        Notify(key, value);
    }

    public void SetClientSettingString(ProfileSettingsKeys key, string value)
    {
        SetSetting("Client Settings", key.ToString(), value);
        _settingsCache.TryRemove(key.ToString(), out var res);
        Notify(key, value);

    }

    private void SetSetting(string section, string key, object setting)
    {
        var _configuration = GetCurrentProfile();

        if (setting == null) setting = "";
        if (!_configuration.Contains(section)) _configuration.Add(section);

        if (!_configuration[section].Contains(key))
        {
            _configuration[section].Add(new SharpConfig.Setting(key, setting));
        }
        else
        {
            if (setting is bool)
                _configuration[section][key].BoolValue = (bool)setting;
            else if (setting is float)
                _configuration[section][key].FloatValue = (float)setting;
            else if (setting is double)
                _configuration[section][key].DoubleValue = (double)setting;
            else if (setting is int)
                _configuration[section][key].DoubleValue = (int)setting;
            else if (setting.GetType() == typeof(string))
                _configuration[section][key].StringValue = setting as string;
            else if (setting is string[])
                _configuration[section][key].StringValueArray = setting as string[];
            else
                Logger.Error("Unknown Setting Type - Not Saved ");
        }

        Save();
    }

    public void Save()
    {
        lock (_lock)
        {
            try
            {
                var configuration = GetCurrentProfile();
                configuration.SaveToFile(Path + GetProfileCfgFileName(CurrentProfileName));
            }
            catch (Exception)
            {
                Logger.Error("Unable to save settings!");
            }
        }
    }

    public void RemoveProfile(string profile)
    {
        InputConfigs.Remove(GetProfileCfgFileName(profile));
        InputProfiles.Remove(GetProfileName(profile));

        var profiles = InputProfiles.Keys.ToList();
        _globalSettings.SetClientSetting(GlobalSettingsKeys.SettingsProfiles, profiles.ToArray());

        try
        {
            File.Delete(Path + GetProfileCfgFileName(profile));
        }
        catch
        {
        }

        CurrentProfileName = "default";
    }

    public void RenameProfile(string oldName, string newName)
    {
        InputConfigs[GetProfileCfgFileName(newName)] = InputConfigs[GetProfileCfgFileName(oldName)];
        InputProfiles[GetProfileName(newName)] = InputProfiles[GetProfileName(oldName)];

        InputConfigs.Remove(GetProfileCfgFileName(oldName));
        InputProfiles.Remove(GetProfileName(oldName));

        var profiles = InputProfiles.Keys.ToList();
        _globalSettings.SetClientSetting(GlobalSettingsKeys.SettingsProfiles, profiles.ToArray());

        CurrentProfileName = "default";

        InputConfigs[GetProfileCfgFileName(newName)].SaveToFile(GetProfileCfgFileName(newName));

        try
        {
            File.Delete(Path + GetProfileCfgFileName(oldName));
        }
        catch
        {
        }
    }

    public void CopyProfile(string profileToCopy, string profileName)
    {
        var config = Configuration.LoadFromFile(Path + GetProfileCfgFileName(profileToCopy));
        InputConfigs[GetProfileCfgFileName(profileName)] = config;
        UpgradeProfileSettings(GetProfileCfgFileName(profileName), config);

        var inputProfile = new Dictionary<InputBinding, InputDevice>();
        InputProfiles[GetProfileName(profileName)] = inputProfile;

        foreach (InputBinding bind in Enum.GetValues(typeof(InputBinding)))
        {
            var device = GetControlSetting(bind, config);

            if (device != null) inputProfile[bind] = device;
        }

        var profiles = InputProfiles.Keys.ToList();
        _globalSettings.SetClientSetting(GlobalSettingsKeys.SettingsProfiles, profiles.ToArray());

        CurrentProfileName = "default";

        InputConfigs[GetProfileCfgFileName(profileName)].SaveToFile(Path + GetProfileCfgFileName(profileName), new UTF8Encoding(false, true));
    }
}