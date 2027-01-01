using System;
using System.Collections.Generic;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models;

/// <summary>The settings that the SRS panel inside DCS can turn on and off, by the names of their keys.</summary>
public static class ControlPanelSwitches
{
    private static readonly ProfileSettingsKeys[] OfProfile =
    [
        ProfileSettingsKeys.AlwaysAllowHotasControls,
        ProfileSettingsKeys.AllowDCSPTT,
        ProfileSettingsKeys.RadioSwitchIsPTT,
        ProfileSettingsKeys.AlwaysAllowTransponderOverlay,
        ProfileSettingsKeys.DisableExpansionRadios,
        ProfileSettingsKeys.RadioBackgroundNoiseEffect,
        ProfileSettingsKeys.AmbientCockpitNoiseEffect,
        ProfileSettingsKeys.AmbientCockpitIntercomNoiseEffect
    ];

    private static readonly GlobalSettingsKeys[] ForAllProfiles =
    [
        GlobalSettingsKeys.ShowTransmitterName,
        GlobalSettingsKeys.VOX,
        GlobalSettingsKeys.Denoise,
        GlobalSettingsKeys.IncomingAudioAGC
    ];

    public static Dictionary<string, bool> Read(GlobalSettingsStore settings)
    {
        var values = OfProfile.ToDictionary(key => key.ToString(), settings.ProfileSettingsStore.GetClientSettingBool);
        foreach (var key in ForAllProfiles) values[key.ToString()] = settings.GetClientSettingBool(key);
        return values;
    }

    /// <summary>Ignores settings that the panel has no switch for.</summary>
    public static void Set(GlobalSettingsStore settings, string name, bool on)
    {
        var ofProfile = Array.FindIndex(OfProfile, key => key.ToString() == name);
        var forAll = Array.FindIndex(ForAllProfiles, key => key.ToString() == name);
        if (ofProfile >= 0) settings.ProfileSettingsStore.SetClientSettingBool(OfProfile[ofProfile], on);
        else if (forAll >= 0) settings.SetClientSetting(ForAllProfiles[forAll], on);
    }
}
