using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models;

public struct DCSLosCheckRequest
{
    public string id;
    public long seq;
    public uint unitId;
    public LatLngPosition position;
}
