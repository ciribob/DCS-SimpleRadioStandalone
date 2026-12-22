using Ciribob.DCS.SimpleRadio.Standalone.Client.Properties;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.UI;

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