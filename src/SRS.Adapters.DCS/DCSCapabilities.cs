using System.Text.Json.Serialization;
using SRS.Radios.State;

namespace SRS.Adapters.DCS;

/// <summary>What the export script can read in the aircraft's cockpit.</summary>
internal struct DCSCapabilities
{
    [JsonPropertyName("dcsPtt")] public bool PTT { get; set; }
    [JsonPropertyName("dcsIFF")] public bool IFF { get; set; }
    [JsonPropertyName("dcsRadioSwitch")] public bool RadioSwitch { get; set; }
    [JsonPropertyName("intercomHotMic")] public bool IntercomHotMic { get; set; }
    [JsonPropertyName("desc")] public string Description { get; set; }

    public static DCSCapabilities From(AircraftCapabilities can)
    {
        return new DCSCapabilities
        {
            PTT = can.pushToTalk, IFF = can.transponder, RadioSwitch = can.radioSwitch,
            IntercomHotMic = can.intercomHotMic, Description = can.desc
        };
    }

    public AircraftCapabilities ToCapabilities()
    {
        return new AircraftCapabilities
        {
            pushToTalk = PTT, transponder = IFF, radioSwitch = RadioSwitch,
            intercomHotMic = IntercomHotMic, desc = Description
        };
    }
}
