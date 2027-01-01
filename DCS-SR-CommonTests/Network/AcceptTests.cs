using System.Net.Sockets;
using Ciribob.DCS.SimpleRadio.Standalone.Common.NetCoreServer;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

[TestClass]
public class AcceptTests
{
    [TestMethod]
    public void OnlyAFailureToAcceptAtAllMakesTheServerWait()
    {
        Assert.IsFalse(TcpServer.AcceptNeedsPause(SocketError.ConnectionReset));
        Assert.IsFalse(TcpServer.AcceptNeedsPause(SocketError.ConnectionAborted));
        Assert.IsTrue(TcpServer.AcceptNeedsPause(SocketError.TooManyOpenSockets));
        Assert.IsTrue(TcpServer.AcceptNeedsPause(SocketError.NoBufferSpaceAvailable));
    }
}
