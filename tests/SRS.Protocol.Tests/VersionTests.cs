using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace SRS.Protocol.Tests;

[TestClass]
public class VersionTests
{
    /// <summary>Older clients and servers stop at anything else, such as 2.6.0-rc.1.</summary>
    [TestMethod]
    public void OthersGetFourNumbers()
    {
        Assert.AreEqual("2.6.0.0", SRSVersion.FourNumbers(new Version(2, 6)));
        Assert.AreEqual("2.6.0.0", SRSVersion.FourNumbers(new Version(2, 6, 0)));
        Assert.AreEqual("2.6.0.1", SRSVersion.FourNumbers(new Version(2, 6, 0, 1)));
        Assert.MatchesRegex(@"^\d+\.\d+\.\d+\.\d+$", SRSVersion.Protocol);

        var sent = NetworkMessage.Decode(new NetworkMessage().Encode());
        Assert.AreEqual(SRSVersion.Protocol, sent!.Version);
    }
}
