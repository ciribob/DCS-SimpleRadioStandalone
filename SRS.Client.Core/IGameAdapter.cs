using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client;

/// <summary>
///     Links a client to a game or another program. It is given the <see cref="ClientSession" /> and reports to it:
///     radios (<see cref="ClientSession.UpdateRadiosAsync" />), side, name and position. Without any, a client can still
///     use External AWACS mode. Disposing it ends the link; it isn't started again.
/// </summary>
public interface IGameAdapter : IDisposable
{
    void Start();
}