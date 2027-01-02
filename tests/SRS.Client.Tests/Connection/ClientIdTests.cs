using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Net;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace SRS.Client.Tests.Connection;

[TestClass]
public class ClientIdTests
{
    [TestMethod]
    [DataRow("X6IN9-DKHECHnOB-YScQ4w", DisplayName = "SRS")]
    [DataRow("8Y4ACdQxDBZgKPnnGZNvuz", DisplayName = "SkyEye: base57")]
    [DataRow("q7Lk2MxZ0aPvB9sTnR4yHd", DisplayName = "DCS Olympus: any letters and digits")]
    public void AValidIdIsFound(string id)
    {
        var clients = new ConnectedClients { [id] = new RemoteClient(new ClientData { ClientGuid = id, Name = "Ann" }) };
        Assert.AreEqual("Ann", clients[ShortGuid.Decode(id)].Name);
        Assert.IsTrue(clients.ContainsKey(id));
        Assert.IsTrue(clients.TryRemove(id, out _));
        Assert.IsFalse(clients.TryGetValue(id, out _));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("not a guid")]
    [DataRow("not a guid, but 22 lng")]
    [DataRow("!!!!!!!!!!!!!!!!!!!!!!")]
    [DataRow("X6IN9-DKHECHnOB-YScQ4", DisplayName = "too short")]
    [DataRow("X6IN9-DKHECHnOB-YScQ4w==", DisplayName = "with padding")]
    [DataRow("1becae55-7c5d-4397-a623-dae3cb6dfefd")]
    public void AnInvalidIdIsRefused(string id)
    {
        var clients = new ConnectedClients();
        Assert.IsFalse(ShortGuid.TryDecode(id, out _));
        Assert.ThrowsExactly<FormatException>(() => ShortGuid.Decode(id));
        Assert.IsFalse(clients.TryGetValue(id, out _));
        Assert.IsFalse(clients.TryRemove(id, out _));
        Assert.IsFalse(clients.ContainsKey(id));
    }

    [TestMethod]
    public void AShortGuidKeepsItsGuid()
    {
        for (var i = 0; i < 10_000; i++)
        {
            var guid = Guid.NewGuid();
            Assert.AreEqual(guid, ShortGuid.Decode(ShortGuid.Encode(guid)));
        }
    }
}
