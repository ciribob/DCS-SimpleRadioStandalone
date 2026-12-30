using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

public class Ambient
{
    //  public float pitch = 1.0f;
    public string abType = "";
    public float vol = 0.15f;

    // Null if the sender doesn't say, as with older versions
    public bool? engineOn;
    public bool? open; // canopy or door

    public override bool Equals(object obj)
    {
        if (obj == null || GetType() != obj.GetType())
            return false;

        var compare = (Ambient)obj;

        if (vol != compare.vol) return false;

        if (abType != compare.abType) return false;

        if (engineOn != compare.engineOn || open != compare.open) return false;

        return true;
    }

    // https://stackoverflow.com/a/61730200
    public override int GetHashCode() => HashCode.Combine(vol, abType, engineOn, open);

    public Ambient Copy()
    {
        return new Ambient
        {
            vol = vol,
            abType = abType,
            engineOn = engineOn,
            open = open
        };
    }
}