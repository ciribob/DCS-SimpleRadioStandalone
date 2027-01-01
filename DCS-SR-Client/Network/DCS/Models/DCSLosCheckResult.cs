using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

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
    public LatLngPosition myPosition;
    public LatLngPosition theirPosition;

    public override string ToString()
    {
        return $"[id {id} seq {seq} clear {clear}]";
    }
}
