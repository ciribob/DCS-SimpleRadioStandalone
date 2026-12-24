using System;
using System.Threading.Tasks;
using NLog;
using SRS.Client.Core;

namespace SRS.Adapters.DCS;

/// <summary>Learns from DCS which SRS server belongs to the DCS server the player has joined.</summary>
public sealed class DCSAutoConnect : IDisposable
{
    private const int DefaultPort = 5002;
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly UDPListener _listener;

    /// <param name="serverFound">Called with its address and port.</param>
    public DCSAutoConnect(Func<int> port, Func<string, Task> serverFound)
    {
        _listener = new UDPListener("DCS auto connect", port, message =>
        {
            _ = TellAsync(serverFound, Address(message));
            return Task.CompletedTask;
        });
    }

    // not waited for: the user may be asked, and meanwhile DCS can move to another server
    private static async Task TellAsync(Func<string, Task> serverFound, string address)
    {
        try
        {
            await serverFound(address);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, $"Could not connect to {address}");
        }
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