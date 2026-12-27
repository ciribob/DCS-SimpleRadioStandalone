using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

[TestClass]
public class HttpServerTests
{
    [TestMethod]
    [DataRow("0.0.0.0", "http://*:8080/")]
    [DataRow("localhost", "http://localhost:8080/")]
    [DataRow("192.168.1.10", "http://192.168.1.10:8080/")]
    [DataRow("*", "http://*:8080/")]
    public void GetListenerPrefixTest(string address, string expected)
    {
        Assert.AreEqual(expected, HttpServer.GetListenerPrefix(address, 8080));
    }
}
