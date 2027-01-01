namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models;

public struct DCSLosCheckResult
{
    public string id;
    public long seq;
    public bool clear;
    public double edge;
    public double myHeight;
    public double otherHeight;
    public double seaShare;

    public override string ToString()
    {
        return $"[id {id} seq {seq} clear {clear}]";
    }
}
