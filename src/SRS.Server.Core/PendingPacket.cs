using System.Net;

namespace SRS.Server.Core;

internal class PendingPacket
{
    public required IPEndPoint ReceivedFrom { get; set; }
    public required byte[] RawBytes { get; set; }
}