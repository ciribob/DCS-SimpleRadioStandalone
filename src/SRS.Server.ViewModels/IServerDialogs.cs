using System.Threading.Tasks;
using SRS.Updates;

namespace SRS.Server.ViewModels;

/// <summary>What the windows of a server have to tell or ask the user. The words are up to the user interface.</summary>
public interface IServerDialogs : IUpdateDialogs
{
    /// <summary>Most likely another program uses the port.</summary>
    Task ShowStartFailedAsync(string reason, int port);

    Task<bool> AskToKickAsync(string player);
    Task<bool> AskToBanAsync(string player);

    /// <summary>Opens a web page.</summary>
    void Open(string page);
}