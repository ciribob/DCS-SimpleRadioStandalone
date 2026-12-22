namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>What the overlays say. Each user interface passes in its own translation.</summary>
public sealed record OverlayWords
{
    public string NoRadio { get; init; } = "No Radio";
    public string Unknown { get; init; } = "Unknown";
    public string Intercom { get; init; } = "INTERCOM";
    public string NoIntercom { get; init; } = "NO INTERCOM";
    public string DataLink { get; init; } = "DL";
    public string Off { get; init; } = "OFF";
    public string HotasControls { get; init; } = "HOTAS Controls";
    public string CockpitControls { get; init; } = "Cockpit Controls";
    public string SimultaneousOn { get; init; } = "Simul. Transmission ON";
    public string SimultaneousOff { get; init; } = "Simul. Transmission OFF";
    public string AvailableInCockpit { get; init; } = "Available in Cockpit";
    public string DisabledInSRS { get; init; } = "- Disabled in SRS";
    public string OverlayOnly { get; init; } = "Not Available - SRS Overlay Controls Only";
    public string NotAvailable { get; init; } = "Not Available";
}