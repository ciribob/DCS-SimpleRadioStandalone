using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using NLog;
using SharpConfig;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

public class GlobalSettingsStore : ObservableSettingsStore<GlobalSettingsKeys>
{
    private static readonly string CFG_FILE_NAME = "global.cfg";

    //private static readonly string PREVIOUS_CFG_FILE_NAME = "client.cfg";

    private readonly Lock _lock = new();
    private readonly Configuration _configuration;

    //cache all the settings in their correct types for speed
    //fixes issue where we access settings a lot and have issues
    private readonly ConcurrentDictionary<string, object> _settingsCache = new();

    private readonly Dictionary<string, string[]> defaultArraySettings = new()
    {
        { GlobalSettingsKeys.SettingsProfiles.ToString(), new[] { "default.cfg" } }
    };

    private static readonly int CurrentVersion = 2;

    private readonly Dictionary<string, string> defaultGlobalSettings = new()
    {
        { GlobalSettingsKeys.Version.ToString(), "0" },
        { GlobalSettingsKeys.AutoConnect.ToString(), "true" },
        { GlobalSettingsKeys.AutoConnectPrompt.ToString(), "false" },
        { GlobalSettingsKeys.AutoConnectMismatchPrompt.ToString(), "true" },
        { GlobalSettingsKeys.RadioOverlayTaskbarHide.ToString(), "false" },
        { GlobalSettingsKeys.RefocusDCS.ToString(), "false" },
        { GlobalSettingsKeys.ExpandControls.ToString(), "false" },

        { GlobalSettingsKeys.MinimiseToTray.ToString(), "false" },
        { GlobalSettingsKeys.StartMinimised.ToString(), "false" },


        { GlobalSettingsKeys.AudioInputDeviceId.ToString(), "" },
        { GlobalSettingsKeys.AudioOutputDeviceId.ToString(), "" },
        { GlobalSettingsKeys.MicAudioOutputDeviceId.ToString(), "" },

        { GlobalSettingsKeys.LastServer.ToString(), "127.0.0.1" },

        { GlobalSettingsKeys.MicBoost.ToString(), "0.514" },
        { GlobalSettingsKeys.SpeakerBoost.ToString(), "0.514" },

        { GlobalSettingsKeys.RadioX.ToString(), "300" },
        { GlobalSettingsKeys.RadioY.ToString(), "300" },
        { GlobalSettingsKeys.RadioSize.ToString(), "1.0" },
        { GlobalSettingsKeys.RadioOpacity.ToString(), "1.0" },

        { GlobalSettingsKeys.RadioWidth.ToString(), "122" },
        { GlobalSettingsKeys.RadioHeight.ToString(), "270" },

        { GlobalSettingsKeys.ClientX.ToString(), "200" },
        { GlobalSettingsKeys.ClientY.ToString(), "200" },

        { GlobalSettingsKeys.AwacsX.ToString(), "300" },
        { GlobalSettingsKeys.AwacsY.ToString(), "300" },

        //    {GlobalSettingsKeys.CliendIdShort.ToString(), ShortGuid.NewGuid().ToString()},
        { GlobalSettingsKeys.ClientIdLong.ToString(), Guid.NewGuid().ToString() },

        { GlobalSettingsKeys.DCSLOSOutgoingUDP.ToString(), "9086" },
        { GlobalSettingsKeys.DCSIncomingUDP.ToString(), "9084" },
        { GlobalSettingsKeys.CommandListenerUDP.ToString(), "9040" },
        { GlobalSettingsKeys.CommandListenerWebSocket.ToString(), "9041" },
        { GlobalSettingsKeys.CommandListenerWebSocketOrigins.ToString(), string.Empty },
        { GlobalSettingsKeys.OutgoingDCSUDPInfo.ToString(), "7080" },
        { GlobalSettingsKeys.OutgoingDCSUDPOther.ToString(), "7082" },
        { GlobalSettingsKeys.DCSIncomingGameGUIUDP.ToString(), "5068" },
        { GlobalSettingsKeys.DCSLOSIncomingUDP.ToString(), "9085" },
        { GlobalSettingsKeys.DCSAutoConnectUDP.ToString(), "5069" },

        { GlobalSettingsKeys.Denoise.ToString(), "true" },
        { GlobalSettingsKeys.DenoiseAttenuation.ToString(), "-30" },

        { GlobalSettingsKeys.IncomingAudioAGC.ToString(), "true" },
        { GlobalSettingsKeys.IncomingAudioAGCTarget.ToString(), "-8" },
        { GlobalSettingsKeys.IncomingAudioAGCDecrement.ToString(), "-60" },
        { GlobalSettingsKeys.IncomingAudioAGCLevelMax.ToString(), "40" },
        { GlobalSettingsKeys.IncomingAudioAGCAttack.ToString(), "20" },
        { GlobalSettingsKeys.IncomingAudioAGCRelease.ToString(), "80" },

        { GlobalSettingsKeys.LastSeenName.ToString(), "" },

        { GlobalSettingsKeys.CheckForBetaUpdates.ToString(), "false" },

        { GlobalSettingsKeys.AllowMultipleInstances.ToString(), "false" },

        { GlobalSettingsKeys.DisableWindowVisibilityCheck.ToString(), "false" },
        { GlobalSettingsKeys.PlayConnectionSounds.ToString(), "true" },

        { GlobalSettingsKeys.RequireAdmin.ToString(), "false" },

        { GlobalSettingsKeys.AutoSelectSettingsProfile.ToString(), "false" },

        { GlobalSettingsKeys.LotATCIncomingUDP.ToString(), "10710" },
        { GlobalSettingsKeys.LotATCOutgoingUDP.ToString(), "10711" },
        { GlobalSettingsKeys.LotATCHeightOffset.ToString(), "50" },


        { GlobalSettingsKeys.VAICOMIncomingUDP.ToString(), "33501" },
        { GlobalSettingsKeys.VAICOMTXInhibitEnabled.ToString(), "false" },
        { GlobalSettingsKeys.ShowTransmitterName.ToString(), "true" },

        { GlobalSettingsKeys.IdleTimeOut.ToString(), "600" }, // 10 mins

        { GlobalSettingsKeys.AllowRecording.ToString(), "false" },
        { GlobalSettingsKeys.RecordAudio.ToString(), "false" },
        { GlobalSettingsKeys.SingleFileMixdown.ToString(), "false" },
        { GlobalSettingsKeys.RecordingFormat.ToString(), "mp3" },
        { GlobalSettingsKeys.DisallowedAudioTone.ToString(), "false" },

        { GlobalSettingsKeys.VOX.ToString(), "false" },
        { GlobalSettingsKeys.VOXMinimumTime.ToString(), "300" },
        { GlobalSettingsKeys.VOXMinimumDB.ToString(), "-59.0" },


        { GlobalSettingsKeys.AllowXInputController.ToString(), "false" },
        { GlobalSettingsKeys.LastPresetsFolder.ToString(), string.Empty },
        
        { GlobalSettingsKeys.DISEntityID.ToString(), "-1" },
        { GlobalSettingsKeys.DarkMode.ToString(), "false" }
    };

    private readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private GlobalSettingsStore()
    {
        //check commandline
        var args = Environment.GetCommandLineArgs();

        foreach (var arg in args)
            if (arg.Trim().StartsWith("-cfg="))
            {
                Path = arg.Trim().Replace("-cfg=", "").Trim();
                if (!Path.EndsWith("\\")) Path = Path + "\\";
                Logger.Info($"Found -cfg loading: {Path + ConfigFileName}");
            }

        try
        {
            var count = 0;
            while (IsFileLocked(new FileInfo(Path + ConfigFileName)) && count < 10)
            {
                Thread.Sleep(200);
                count++;
            }

            _configuration = Configuration.LoadFromFile(Path + ConfigFileName);
            UpgradeSettings();
        }
        catch (FileNotFoundException)
        {
            Logger.Info(
                $"Did not find client config file at path ${Path}/${ConfigFileName}, initialising with default config");

            _configuration = new Configuration
            {
                new Section("Position Settings"),
                new Section("Client Settings"),
                new Section("Network Settings")
            };
            SetClientSetting(GlobalSettingsKeys.Version, CurrentVersion);
            Save();
        }
        catch (ParserException ex)
        {
            Logger.Error(ex,
                "Failed to parse client config, potentially corrupted. Creating backing and re-initialising with default config");

            //TODO show error?
            // MessageBox.Show("Failed to read client config, it might have become corrupted.\n" +
            //                 "SRS will create a backup of your current config file (client.cfg.bak) and initialise using default settings.",
            //     "Config error",
            //     MessageBoxButton.OK,
            //     MessageBoxImage.Error);

            try
            {
                File.Copy(Path + ConfigFileName, Path + ConfigFileName + ".bak", true);
            }
            catch (Exception e)
            {
                Logger.Error(e, "Failed to create backup of corrupted config file, ignoring");
            }

            _configuration = new Configuration
            {
                new Section("Position Settings"),
                new Section("Client Settings"),
                new Section("Network Settings")
            };
            SetClientSetting(GlobalSettingsKeys.Version, CurrentVersion);

            Save();
        }

        ProfileSettingsStore = new ProfileSettingsStore(this);
    }

    public string ConfigFileName { get; } = CFG_FILE_NAME;
    public ProfileSettingsStore ProfileSettingsStore { get; }

    public static string Path { get; set; } = "";

    public static GlobalSettingsStore Instance { get; } = new();

    public static bool IsFileLocked(FileInfo file)
    {
        if (!file.Exists) return false;

        try
        {
            using (var stream = file.Open(FileMode.Open, FileAccess.Read, FileShare.None))
            {
                stream.Close();
            }
        }
        catch (IOException)
        {
            //the file is unavailable because it is:
            //still being written to
            //or being processed by another thread
            //or does not exist (has already been processed)
            return true;
        }

        //file is not locked
        return false;
    }

    public void SetClientSetting(GlobalSettingsKeys key, string[] strArray)
    {
        SetSetting("Client Settings", key.ToString(), strArray);
        Notify(key, strArray);
    }

    public SharpConfig.Setting GetPositionSetting(GlobalSettingsKeys key)
    {
        return GetSetting("Position Settings", key.ToString());
    }

    public void SetPositionSetting(GlobalSettingsKeys key, double value)
    {
        _settingsCache.TryRemove(key.ToString(), out _);
        SetSetting("Position Settings", key.ToString(), value.ToString(CultureInfo.InvariantCulture));
        Notify(key, value);
    }

    public int GetClientSettingInt(GlobalSettingsKeys key)
    {
        if (_settingsCache.TryGetValue(key.ToString(), out var val)) return (int)val;

        var setting = GetSetting("Client Settings", key.ToString());
        if (setting.RawValue.Length == 0) return 0;
        _settingsCache[key.ToString()] = setting.IntValue;
        return setting.IntValue;
    }

    public double GetClientSettingDouble(GlobalSettingsKeys key)
    {
        if (_settingsCache.TryGetValue(key.ToString(), out var val)) return (double)val;

        var setting = GetSetting("Client Settings", key.ToString());
        if (setting.RawValue.Length == 0) return 0D;
        _settingsCache[key.ToString()] = setting.DoubleValue;
        return setting.DoubleValue;
    }

    public bool GetClientSettingBool(GlobalSettingsKeys key)
    {
        if (_settingsCache.TryGetValue(key.ToString(), out var val)) return (bool)val;

        var setting = GetSetting("Client Settings", key.ToString());
        if (setting.RawValue.Length == 0) return false;
        _settingsCache[key.ToString()] = setting.BoolValue;
        return setting.BoolValue;
    }

    public SharpConfig.Setting GetClientSetting(GlobalSettingsKeys key)
    {
        return GetSetting("Client Settings", key.ToString());
    }

    public void SetClientSetting(GlobalSettingsKeys key, string value, bool raw = false)
    {
        _settingsCache.TryRemove(key.ToString(), out _);
        SetSetting("Client Settings", key.ToString(), value, raw);
        Notify(key, value);
    }

    public void SetClientSetting(GlobalSettingsKeys key, bool value)
    {
        _settingsCache.TryRemove(key.ToString(), out _);
        SetSetting("Client Settings", key.ToString(), value);
        Notify(key, value);
    }

    public void SetClientSetting(GlobalSettingsKeys key, int value)
    {
        _settingsCache.TryRemove(key.ToString(), out _);
        SetSetting("Client Settings", key.ToString(), value);
        Notify(key, value);
    }

    public void SetClientSetting(GlobalSettingsKeys key, double value)
    {
        _settingsCache.TryRemove(key.ToString(), out _);
        SetSetting("Client Settings", key.ToString(), value);
        Notify(key, value);
    }


    public int GetNetworkSetting(GlobalSettingsKeys key)
    {
        var networkSetting = GetSetting("Network Settings", key.ToString());

        if (networkSetting == null || networkSetting.RawValue.Length == 0)
        {
            var defaultSetting = defaultGlobalSettings[key.ToString()];
            networkSetting.IntValue = int.Parse(defaultSetting, CultureInfo.InvariantCulture);
        }

        return networkSetting.IntValue;
    }

    public void SetNetworkSetting(GlobalSettingsKeys key, int value)
    {
        SetSetting("Network Settings", key.ToString(), value.ToString(CultureInfo.InvariantCulture));
        Notify(key, value);
    }

    private SharpConfig.Setting GetSetting(string section, string setting)
    {
        if (!_configuration.Contains(section)) _configuration.Add(section);

        if (!_configuration[section].Contains(setting))
        {
            if (defaultGlobalSettings.ContainsKey(setting))
            {
                //save
                _configuration[section]
                    .Add(new SharpConfig.Setting(setting, defaultGlobalSettings[setting]));

                Save();
            }
            else if (defaultArraySettings.ContainsKey(setting))
            {
                //save
                _configuration[section]
                    .Add(new SharpConfig.Setting(setting, defaultArraySettings[setting]));

                Save();
            }
            else
            {
                _configuration[section]
                    .Add(new SharpConfig.Setting(setting, ""));
                Save();
            }
        }

        return _configuration[section][setting];
    }

    private void SetSetting(string section, string key, object setting, bool raw = false)
    {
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
            else if (setting.GetType() == typeof(string))
            {
                if (raw)
                    _configuration[section][key].RawValue = setting as string;
                else
                    _configuration[section][key].StringValue = setting as string;
            }
            else if (setting is string[])
                _configuration[section][key].StringValueArray = setting as string[];
            else if (setting is int)
                _configuration[section][key].IntValue = (int)setting;
            else if (setting is double)
                _configuration[section][key].DoubleValue = (double)setting;
            else
                Logger.Error("Unknown Setting Type - Not Saved ");
        }

        Save();
    }


    private void Save()
    {
        lock (_lock)
        {
            try
            {
                _configuration.SaveToFile(Path + ConfigFileName, new UTF8Encoding(false, true));
            }
            catch (Exception)
            {
                Logger.Error("Unable to save settings!");
            }
        }
    }

    private void UpgradeSettings()
    {
        var loadedVersion = GetClientSettingInt(GlobalSettingsKeys.Version);

        if (loadedVersion == 0)
        {
            // Update to V1:
            // * Force enable AGC again.
            // * Fix up the values.
            // SetClientSetting(GlobalSettingsKeys.AGC, true);
            // SetClientSetting(GlobalSettingsKeys.AGCLevelMax, 45);
            // SetClientSetting(GlobalSettingsKeys.AGCTarget, 14000);

            // Upgrade done
            SetClientSetting(GlobalSettingsKeys.Version, 1);

            Save();
            loadedVersion = 1;
        }

        if (loadedVersion == 1)
        {
            // Change AGC system from Speex (and the weird 'target') to NAudio, which is expressed in dbFS.
            // Speex's target _could_ be understood as simply a sample ratio between the desired target and max pcm16.
            var agcTarget = GetClientSettingInt(GlobalSettingsKeys.IncomingAudioAGCTarget);
            // Versions before 2.3.2.0 didn't save it: then this is the new default already, which is below 0.
            if (agcTarget > 0)
            {
                var pcmRatio = (double)agcTarget / short.MaxValue;
                var targetDbFS = (int)Math.Floor(VolumeConversionHelper.LinearToDecibels(pcmRatio));
                SetClientSetting(GlobalSettingsKeys.IncomingAudioAGCTarget, targetDbFS);
            }

            SetClientSetting(GlobalSettingsKeys.Version, 2);
            loadedVersion = 2;
        }
    }
}
