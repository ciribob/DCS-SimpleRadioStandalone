using SRS.Client.ViewModels;
using SRS.Texts;

namespace SRS.Client.Desktop;

/// <summary>What isn't translated yet stays English.</summary>
public static class TranslatedWords
{
    public static ClientWords Get()
    {
        return new ClientWords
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