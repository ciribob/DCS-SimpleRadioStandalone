using System.Collections.Generic;
using System.Net;

namespace SRS.Server.Core;

internal class OutgoingUDPPackets
{
    public required IReadOnlyCollection<IPEndPoint> OutgoingEndPoints { get; set; }
    public required byte[] ReceivedPacket { get; set; }
}