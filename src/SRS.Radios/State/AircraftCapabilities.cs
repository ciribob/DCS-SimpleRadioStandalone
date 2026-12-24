namespace SRS.Radios.State;

/// <summary>What can be controlled from inside the aircraft, to tell the player.</summary>
public struct AircraftCapabilities
{
    public bool pushToTalk;
    public bool transponder;
    public bool radioSwitch;
    public bool intercomHotMic;

    /// <summary>In words, by whoever made the link to the aircraft.</summary>
    public string desc;
}
