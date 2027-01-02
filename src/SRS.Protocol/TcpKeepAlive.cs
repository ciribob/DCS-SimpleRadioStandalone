using System;
using System.Net.Sockets;

namespace SRS.Protocol;

/// <summary>
///     Lets the operating system check a quiet connection. That keeps routers from forgetting it, and notices in about
///     45 s that the other side vanished (power, network). By default it only starts after two hours.
/// </summary>
internal static class TcpKeepAlive
{
    private const int StartAfterSeconds = 30;
    private const int RepeatSeconds = 5;
    private const int Attempts = 3;

    /// <returns>False if the times can't be set here. Then the system's own apply.</returns>
    public static bool TryEnable(Socket socket)
    {
        try
        {
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveTime, StartAfterSeconds);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveInterval, RepeatSeconds);
            socket.SetSocketOption(SocketOptionLevel.Tcp, SocketOptionName.TcpKeepAliveRetryCount, Attempts);
            return true;
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException or PlatformNotSupportedException)
        {
            return false;
        }
    }
}
