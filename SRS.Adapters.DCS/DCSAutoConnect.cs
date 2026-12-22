using System;
using System.Threading.Tasks;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS;

/// <summary>Learns from DCS which SRS server belongs to the DCS server the player has joined.</summary>
public sealed class DCSAutoConnect : IDisposable
{
    private const int DefaultPort = 5002;
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly UDPListener _listener;

    /// <param name="serverFound">Called with its address and port.</param>
    public DCSAutoConnect(Func<int> port, Func<string, Task> serverFound)
    {
        _listener = new UDPListener("DCS auto connect", port, message => serverFound(Address(message)));
    }

    public void Dispose()
    {
        _listener.Dispose();
        Logger.Info("DCS auto connect listener stopped");
    }

    public void Start()
    {
        _listener.Start();
        Logger.Info("DCS auto connect listener started");
    }

    public static string Address(string message)
    {
        var parts = message.Split(':');
        return parts.Length > 1 ? $"{parts[0].Trim()}:{parts[1].Trim()}" : $"{parts[0].Trim()}:{DefaultPort}";
    }
}