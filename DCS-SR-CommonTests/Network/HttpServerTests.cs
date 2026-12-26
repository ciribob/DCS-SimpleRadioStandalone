using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

[TestClass]
public class HttpServerTests
{
    [TestMethod]
    [DataRow("0.0.0.0", false, "http://*:8080/")]
    [DataRow("0.0.0.0", true, "http://0.0.0.0:8080/")]
    [DataRow("localhost", false, "http://localhost:8080/")]
    [DataRow("localhost", true, "http://localhost:8080/")]
    [DataRow("192.168.1.10", false, "http://192.168.1.10:8080/")]
    [DataRow("*", false, "http://*:8080/")]
    public void GetListenerPrefixTest(string address, bool isWindows, string expected)
    {
        Assert.AreEqual(expected, HttpServer.GetListenerPrefix(address, 8080, isWindows));
    }
}
