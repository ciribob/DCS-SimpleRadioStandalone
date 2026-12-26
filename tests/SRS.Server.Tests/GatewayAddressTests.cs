using System.Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Server.Core;

namespace SRS.Server.Tests;

[TestClass]
public class GatewayAddressTests
{
    [TestMethod]
    [DataRow("10.0.0.5", "10.0.0.5", true)]
    [DataRow("10.0.0.5", "10.0.0.6", false)]
    [DataRow("192.168.1.0/24", "192.168.1.255", true)]
    [DataRow("192.168.1.0/24", "192.168.2.0", false)]
    [DataRow("192.168.1.77/24", "192.168.1.3", true)]
    [DataRow("172.16.0.0/12", "172.31.255.255", true)]
    [DataRow("172.16.0.0/12", "172.32.0.0", false)]
    [DataRow("0.0.0.0/0", "8.8.8.8", true)]
    [DataRow("10.0.0.10-10.0.1.20", "10.0.0.200", true)]
    [DataRow("10.0.0.10-10.0.1.20", "10.0.1.21", false)]
    [DataRow("10.0.0.10 - 10.0.0.20", "10.0.0.15", true)]
    [DataRow("10.0.0.1, 10.0.0.2;10.0.0.3", "10.0.0.3", true)]
    [DataRow("10.0.0.5", "::ffff:10.0.0.5", true)]
    [DataRow("fd00::/8", "fd12::1", true)]
    [DataRow("fd00::/8", "10.0.0.5", false)]
    [DataRow("", "10.0.0.5", false)]
    public void AddressesAndRanges(string list, string address, bool contained)
    {
        Assert.AreEqual(contained, new AddressList(list).Contains(IPAddress.Parse(address)));
    }

    [TestMethod]
    [DataRow("10.0.0.0/33")]
    [DataRow("10.0.0.0/")]
    [DataRow("10.0.0.0/x")]
    [DataRow("10.0.0.20-10.0.0.10")]
    [DataRow("10.0.0.1-10")]
    [DataRow("10.0.0/24")]
    [DataRow("10")]
    [DataRow("010.000.000.001")]
    [DataRow("10.0.0.0-fd00::1")]
    [DataRow("my-gateway.example")]
    [DataRow("*")]
    public void AMistakeLetsNobodyIn(string list)
    {
        var addresses = new AddressList(list + ", 10.9.9.9");
        foreach (var address in new[] { "10.0.0.0", "10.0.0.1", "10.0.0.15", "0.0.0.10", "8.8.8.8" })
            Assert.IsFalse(addresses.Contains(IPAddress.Parse(address)), address);
        Assert.IsTrue(addresses.Contains(IPAddress.Parse("10.9.9.9")), "the rest of the list still counts");
    }
}
