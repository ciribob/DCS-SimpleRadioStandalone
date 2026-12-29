using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Net;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace SRS.Client.Tests.Connection;

[TestClass]
public class ClientIdTests
{
    [TestMethod]
    [DataRow("X6IN9-DKHECHnOB-YScQ4w")]
    [DataRow("not a guid")] // programs other than SRS may do this
    [DataRow("!!!!!!!!!!!!!!!!!!!!!!")]
    [DataRow("1becae55-7c5d-4397-a623-dae3cb6dfefd")]
    public void AnyTextIsAnId(string id)
    {
        var clients = new ConnectedClients { [id] = new RemoteClient(new ClientData { ClientGuid = id, Name = "Ann" }) };
        Assert.AreEqual("Ann", clients[ShortGuid.Decode(id)].Name);
        Assert.IsTrue(clients.TryRemove(id, out _));
        Assert.IsFalse(clients.TryGetValue(id, out _));
        Assert.IsFalse(clients.TryGetValue(null, out _));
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

    /// <summary>The first two stand for the same 16 bytes.</summary>
    [TestMethod]
    public void OtherIdsAreKeptApart()
    {
        string[] ids = ["0123456789012345678901", "0123456789012345678902", "not a guid", "Not a guid"];
        Assert.AreEqual(ids.Length, ids.Select(ShortGuid.Decode).Distinct().Count());
        foreach (var id in ids) Assert.AreEqual(ShortGuid.Decode(id), ShortGuid.Decode(id));
    }
}
