using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;

namespace SRS.Client.Net;

/// <summary>What people write for a server: "srs.example.com", "203.0.113.5:5002".</summary>
public static class ServerEndpoint
{
    public const int DefaultPort = 5002;

    /// <summary>Whether both mean the same server, going by the text alone.</summary>
    public static bool IsSame(string one, string other)
    {
        return WithPort(one).Equals(WithPort(other), StringComparison.OrdinalIgnoreCase);

        static string WithPort(string address)
        {
            address = address.Trim();
            return address.Contains(':') ? address : $"{address}:{DefaultPort}";
        }
    }

    /// <summary>Looks the address up. Throws a <see cref="SocketException" /> or <see cref="ArgumentException" /> if it isn't one.</summary>
    /// <param name="lookup">Finds the addresses of a name. That of the system if it isn't given.</param>
    /// <returns>Null when there is no IPv4 address.</returns>
    public static async Task<IPEndPoint?> ResolveAsync(string address, Func<string, Task<IPAddress[]>>? lookup = null)
    {
        var parts = address.Trim().Split(':');
        var port = DefaultPort;
        if (parts.Length > 1 && !int.TryParse(parts[1], out port))
            throw new ArgumentException("The port is not a number");

        var found = await (lookup ?? Dns.GetHostAddressesAsync)(parts[0]);
        var ip = found.FirstOrDefault(ip => ip.AddressFamily == AddressFamily.InterNetwork);
        return ip == null ? null : new IPEndPoint(ip, port);
    }
}
