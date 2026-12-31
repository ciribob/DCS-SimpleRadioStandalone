namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models;

public struct DCSLosCheckRequest
{
    public string id;
    public long seq;
    public double lat;
    public double lng;
    public double alt;
}
