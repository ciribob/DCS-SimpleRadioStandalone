using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Properties;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models;

/// <summary>What the cockpit of this aircraft can do in SRS: the texts behind the ? of the radio overlay.</summary>
public record AircraftControls(string Description, string PTT, string RadioSwitch, string IFF, string HotMic)
{
    public static AircraftControls Of(DCSPlayerRadioInfo radioInfo, ProfileSettingsStore profile)
    {
        if (!radioInfo.IsCurrent())
            return new AircraftControls("", Resources.ValueUnknown, Resources.ValueUnknown, Resources.ValueUnknown, Resources.ValueUnknown);

        var allowPTT = profile.GetClientSettingBool(ProfileSettingsKeys.AllowDCSPTT);
        var srsHotkeys = profile.GetClientSettingBool(ProfileSettingsKeys.AlwaysAllowHotasControls);
        var capabilities = radioInfo.capabilities;

        return new AircraftControls(capabilities.desc,
            Describe(capabilities.dcsPtt, allowPTT),
            Describe(capabilities.dcsRadioSwitch, !srsHotkeys),
            Describe(capabilities.dcsIFF, !profile.GetClientSettingBool(ProfileSettingsKeys.AlwaysAllowTransponderOverlay)),
            capabilities.intercomHotMic ? Describe(true, allowPTT && !srsHotkeys) : Resources.ValueNotAvailable);
    }

    private static string Describe(bool available, bool enabled)
    {
        if (!available) return Resources.OverlayNotAvailable;
        return enabled ? Resources.OverlayAvailableCockpit : $"{Resources.OverlayAvailableCockpit} {Resources.OverlayDisabledSRS}";
    }
}
