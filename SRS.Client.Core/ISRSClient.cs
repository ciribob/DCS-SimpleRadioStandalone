using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Voice;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

/// <summary>
///     One SRS client, for programs that aren't the SRS client itself: connect it to a server, give it radios, and talk and
///     listen with its <see cref="Voice" />. A program can have several.
/// </summary>
/// <remarks>
///     Every handler is awaited before anything else from the server is handled. A handler must not wait for
///     <see cref="DisconnectAsync" /> or for <see cref="StartExternalAwacsAsync" />: they wait for the handler.
/// </remarks>
public interface ISRSClient : IAsyncDisposable, IDisposable
{
    /// <summary>The player and their radios, everyone else on the server, and its settings. Stays the same for good.</summary>
    ClientSession Session { get; }

    bool IsConnected { get; }

    /// <summary>
    ///     Takes sound from a microphone, supplies it for speakers, and takes push-to-talk. Null while not connected, and
    ///     another one for each connection.
    /// </summary>
    VoiceClient Voice { get; }

    /// <summary>There is a connection to this server. Its settings and clients arrive right after this.</summary>
    event Func<IPEndPoint, Task> Connected;

    /// <summary>The connection ended or could not be made. Another one can be made from here.</summary>
    event Func<SRSDisconnect, Task> Disconnected;

    /// <summary>Someone joined or changed (true), or left (false).</summary>
    event Func<SRClientBase, bool, Task> ClientChanged;

    /// <summary>The server has accepted the External AWACS password of this side. The radios follow after this.</summary>
    event Func<int, Task> ExternalAwacsGranted;

    /// <summary>The password was wrong, or the server no longer allows External AWACS mode.</summary>
    event Func<Task> ExternalAwacsEnded;

    /// <summary>Connects, and waits until the server has let the client in and sent its settings and clients.</summary>
    /// <exception cref="SRSConnectionException">It didn't work. The exception says why.</exception>
    /// <exception cref="InvalidOperationException">There already is a connection, or one is being made.</exception>
    Task ConnectAsync(IPEndPoint server, CancellationToken cancellationToken = default);

    /// <summary>Leaves the server, or stops connecting. Waits until that is done. Does nothing without a connection.</summary>
    Task DisconnectAsync();

    /// <summary>
    ///     Asks for the radios of an External AWACS, for a player without a game. <see cref="ClientSession.ExternalAwacs" />
    ///     ends it again.
    /// </summary>
    /// <param name="name">What to be called. Null keeps the name of the session.</param>
    /// <returns>Whether the server accepted the password.</returns>
    Task<bool> StartExternalAwacsAsync(string password, string name = null);
}