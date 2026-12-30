using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

public class Ambient
{
    //  public float pitch = 1.0f;
    public string abType = "";
    public float vol = 0.15f;

    // For the generated cockpit sound. Null from older versions, which get the recording instead.
    public float? rpm; // of the engine in percent, in steps of 10
    public float? speed; // indicated airspeed in knots, in steps of 50
    public bool? open; // canopy or door

    public override bool Equals(object obj)
    {
        if (obj == null || GetType() != obj.GetType())
            return false;

        var compare = (Ambient)obj;

        if (vol != compare.vol) return false;

        if (abType != compare.abType) return false;

        if (rpm != compare.rpm || speed != compare.speed || open != compare.open) return false;

        return true;
    }

    // https://stackoverflow.com/a/61730200
    public override int GetHashCode() => HashCode.Combine(vol, abType, rpm, speed, open);

    public Ambient Copy()
    {
        return new Ambient
        {
            vol = vol,
            abType = abType,
            rpm = rpm,
            speed = speed,
            open = open
        };
    }
}