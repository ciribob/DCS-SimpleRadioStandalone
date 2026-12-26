using System.IO;
using System.Net;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Server.Core;

namespace SRS.Server.Tests;

[TestClass]
public class BanListTests
{
    [TestMethod]
    [DataRow("1.2.3.4")]
    [DataRow("1.2.3.4\r\n")]
    [DataRow("")]
    public void ABanGetsItsOwnLine(string file)
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            File.WriteAllText(path, file);
            new BanList(path).Add(IPAddress.Parse("5.6.7.8"));

            var bans = new BanList(path);
            bans.Load();
            Assert.IsTrue(bans.Contains(IPAddress.Parse("5.6.7.8")));
            Assert.AreEqual(file != "", bans.Contains(IPAddress.Parse("1.2.3.4")));
        }
        finally
        {
            File.Delete(path);
        }
    }
}
