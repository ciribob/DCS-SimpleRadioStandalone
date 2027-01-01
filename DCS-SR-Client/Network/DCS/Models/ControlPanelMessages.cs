using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models;

/// <summary>What the SRS panel inside DCS asks for. See Scripts/DCS-SRS/Scripts/DCS-SRS-ControlPanelGameGUI.lua.</summary>
public class ControlPanelRequest
{
    [JsonConverter(typeof(JsonStringEnumConverter<ControlPanelCommand>))]
    public ControlPanelCommand Command { get; set; }

    /// <summary>For Connect.</summary>
    public string Address { get; set; }

    /// <summary>For Profile, and for Switch: one of <see cref="ControlPanelSwitches" />.</summary>
    public string Name { get; set; }

    /// <summary>For Switch.</summary>
    public bool On { get; set; }

    /// <summary>For Microphone and Speakers: the place in the list, from 0.</summary>
    public int Index { get; set; } = -1;

    /// <summary>For Volume and RadioEffect: 0 to 1, as on the sliders of the client.</summary>
    public double Value { get; set; }

    /// <summary>Whether the answer should have the lists of servers and devices.</summary>
    public bool Lists { get; set; }
}

public enum ControlPanelCommand
{
    Status,
    Connect,
    Disconnect,
    Microphone,
    Speakers,
    Volume,
    Profile,
    Switch,
    RadioEffect,

    /// <summary>Looks for sound devices that came or went since the client started.</summary>
    RefreshSoundDevices,

    /// <summary>The same as Rescan Controller Input Devices in the client.</summary>
    RescanControllers
}

public enum ControlPanelProblem
{
    None,
    InvalidAddress,
    NoAnswer,
    ConnectionLost,
    Microphone,
    Speakers,

    /// <summary>Something unexpected, which is in the log.</summary>
    Failed
}

/// <summary>The answer to every request.</summary>
public class ControlPanelState
{
    /// <summary>Disconnected, Connecting or Connected.</summary>
    public string Connection { get; set; }

    [JsonConverter(typeof(JsonStringEnumConverter<ControlPanelProblem>))]
    public ControlPanelProblem Problem { get; set; }

    public string Address { get; set; }

    /// <summary>The server that DCS reported last, or empty.</summary>
    public string OfferedAddress { get; set; }

    public int Players { get; set; }
    public bool VoIP { get; set; }

    /// <summary>The player's side and radios arrive from DCS, as the light of the client shows it.</summary>
    public bool Game { get; set; }

    public bool LotATC { get; set; }
    public string LotATCName { get; set; }

    /// <summary>As in the client: not while it is connected, or while the audio preview runs.</summary>
    public bool DevicesEnabled { get; set; }

    public double Volume { get; set; }
    public string VolumeText { get; set; }
    public int Microphone { get; set; }
    public int Speakers { get; set; }

    public string Profile { get; set; }

    /// <summary>The client chooses the profile when the aircraft changes.</summary>
    public bool AutomaticProfiles { get; set; }

    public AircraftControls Controls { get; set; }

    public Dictionary<string, bool> Switches { get; set; }
    public double RadioEffect { get; set; }

    public List<ControlPanelServer> Servers { get; set; }
    public List<string> MicrophoneList { get; set; }
    public List<string> SpeakersList { get; set; }
    public List<string> ProfileList { get; set; }
}

public record ControlPanelServer(string Name, string Address);
