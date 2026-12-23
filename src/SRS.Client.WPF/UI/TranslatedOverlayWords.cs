using SRS.Client.ViewModels.Overlays;
using SRS.Client.WPF.Properties;

namespace SRS.Client.WPF.UI;

public static class TranslatedOverlayWords
{
    public static OverlayWords Get()
    {
        return new OverlayWords
        {
            NoRadio = Resources.OverlayNoRadio, Unknown = Resources.ValueUnknown, Intercom = Resources.OverlayIntercom,
            NoIntercom = Resources.OverlayNoIntercom, DataLink = Resources.OverlayMIDS, Off = Resources.ValueOFF,
            HotasControls = Resources.OverlayHotasControls, CockpitControls = Resources.OverlayCockpitControls,
            SimultaneousOn = Resources.OverlaySimulTransON, SimultaneousOff = Resources.OverlaySimulTransOFF,
            AvailableInCockpit = Resources.OverlayAvailableCockpit, DisabledInSRS = Resources.OverlayDisabledSRS,
            OverlayOnly = Resources.OverlayNotAvailable, NotAvailable = Resources.ValueNotAvailable
        };
    }
}