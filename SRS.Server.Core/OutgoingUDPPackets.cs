using System.Collections.Generic;
using System.Net;

namespace SRS.Server.Core;

public class OutgoingUDPPackets
{
    public List<IPEndPoint> OutgoingEndPoints { get; set; }
    public byte[] ReceivedPacket { get; set; }
}