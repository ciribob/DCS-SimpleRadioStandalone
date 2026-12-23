using System.Net;

namespace SRS.Client.Net;

public class TCPClientStatusMessage
{
    public TCPClientStatusMessage(bool connected)
    {
        Connected = connected;
    }

    public TCPClientStatusMessage(bool connected, IPEndPoint address)
    {
        Connected = connected;
        Address = address;
    }

    public IPEndPoint Address { get; }

    public bool Connected { get; }
}