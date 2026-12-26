using System.Net;

namespace SRS.Client.Net;

public class ConnectionStatus
{
    public ConnectionStatus(bool connected)
    {
        Connected = connected;
    }

    public ConnectionStatus(bool connected, IPEndPoint address)
    {
        Connected = connected;
        Address = address;
    }

    public IPEndPoint? Address { get; }

    public bool Connected { get; }
}