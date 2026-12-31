namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models;

public struct DCSLosCheckResult
{
    public string id;
    public long seq;
    public bool legacy;
    public bool clear;
    public double los;
    public double edge;
    public double myHeight;
    public double otherHeight;
    public double sea;

    public override string ToString()
    {
        return $"[id {id} seq {seq} legacy {legacy} clear {clear}]";
    }
}
