using System.Linq;
using System.Text.Json.Serialization;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.State;

namespace SRS.Adapters.DCS;

/// <summary>
///     The player's aircraft and its radios: what the DCS export script sends, and what goes back in
///     <see cref="DCSState" />.
/// </summary>
internal sealed class DCSRadios
{
    [JsonPropertyName("ambient")] public Ambient Ambient { get; set; } = new() { vol = 0.0f, abType = "" };

    [JsonPropertyName("capabilities")] public DCSCapabilities Capabilities { get; set; }

    [JsonPropertyName("control")] public PlayerRadios.RadioSwitchControls Control { get; set; }

    [JsonPropertyName("iff")] public Transponder IFF { get; set; } = new();

    [JsonPropertyName("inAircraft")] public bool InAircraft { get; set; }

    [JsonPropertyName("intercomHotMic")] public bool IntercomHotMic { get; set; }

    [JsonPropertyName("latLng")] public LatLngPosition LatLng { get; set; } = new();

    [JsonPropertyName("name")] public string Name { get; set; } = "";

    [JsonPropertyName("ptt")] public bool PTT { get; set; }

    [JsonPropertyName("radios")] public DCSRadio[] Radios { get; set; } = Enumerable.Range(0, Constants.MAX_RADIOS).Select(_ => new DCSRadio()).ToArray();

    [JsonPropertyName("seat")] public int Seat { get; set; }

    [JsonPropertyName("selected")] public short Selected { get; set; }

    [JsonPropertyName("simultaneousTransmission")] public bool SimultaneousTransmission { get; set; }

    [JsonPropertyName("simultaneousTransmissionControl")] public PlayerRadios.SimultaneousTransmissionControl SimultaneousTransmissionControl { get; set; }

    [JsonPropertyName("unit")] public string Unit { get; set; } = "";

    [JsonPropertyName("unitId")] public uint UnitId { get; set; }

    public static DCSRadios From(PlayerRadios radios)
    {
        return new DCSRadios
        {
            Ambient = radios.ambient,
            Capabilities = DCSCapabilities.From(radios.capabilities),
            Control = radios.control,
            IFF = radios.iff,
            InAircraft = radios.inAircraft,
            IntercomHotMic = radios.intercomHotMic,
            LatLng = radios.latLng,
            Name = radios.name,
            PTT = radios.ptt,
            Radios = [.. radios.radios.Select(radio => DCSRadio.From(radio))],
            Seat = radios.seat,
            Selected = radios.selected,
            SimultaneousTransmission = radios.simultaneousTransmission,
            SimultaneousTransmissionControl = radios.simultaneousTransmissionControl,
            Unit = radios.unit,
            UnitId = radios.unitId
        };
    }

    public PlayerRadios ToPlayerRadios()
    {
        return new PlayerRadios
        {
            ambient = Ambient,
            capabilities = Capabilities.ToCapabilities(),
            control = Control,
            iff = IFF,
            inAircraft = InAircraft,
            intercomHotMic = IntercomHotMic,
            latLng = LatLng,
            name = Name,
            ptt = PTT,
            radios = Radios?.Select(radio => radio?.ToRadio()!).ToArray()!,
            seat = Seat,
            selected = Selected,
            simultaneousTransmission = SimultaneousTransmission,
            simultaneousTransmissionControl = SimultaneousTransmissionControl,
            unit = Unit,
            unitId = UnitId
        };
    }
}
