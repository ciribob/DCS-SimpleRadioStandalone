using SRS.Client.ViewModels.Overlays;
using SRS.Texts;

namespace SRS.Client.Desktop;

public static class TranslatedOverlayWords
{
    public static OverlayWords Get()
    {
        return new OverlayWords
        {
            NoRadio = ClientTexts.OverlayNoRadio, Unknown = ClientTexts.ValueUnknown, Intercom = ClientTexts.OverlayIntercom,
            NoIntercom = ClientTexts.OverlayNoIntercom, DataLink = ClientTexts.OverlayMIDS, Off = ClientTexts.ValueOFF,
            HotasControls = ClientTexts.OverlayHotasControls, CockpitControls = ClientTexts.OverlayCockpitControls,
            SimultaneousOn = ClientTexts.OverlaySimulTransON, SimultaneousOff = ClientTexts.OverlaySimulTransOFF,
            AvailableInCockpit = ClientTexts.OverlayAvailableCockpit, DisabledInSRS = ClientTexts.OverlayDisabledSRS,
            OverlayOnly = ClientTexts.OverlayNotAvailable, NotAvailable = ClientTexts.ValueNotAvailable
        };
    }
}