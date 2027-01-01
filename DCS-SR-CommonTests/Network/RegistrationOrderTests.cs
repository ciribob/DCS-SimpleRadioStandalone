using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>Other threads read the client list while a client is being added to it.</summary>
[TestClass]
public class RegistrationOrderTests : ServerTestBase
{
    /// <summary>The dictionary asks for the key's hash right before it adds an entry: a place to look from.</summary>
    private sealed class Watcher : IEqualityComparer<string>
    {
        public Action Look = () => { };

        public bool Equals(string x, string y) => string.Equals(x, y, StringComparison.Ordinal);

        public int GetHashCode(string value)
        {
            Look();
            return value.GetHashCode();
        }
    }

    [TestMethod]
    public void AClientAlreadyHasItsSessionWhenItAppearsInTheList()
    {
        var watcher = new Watcher();
        var clients = new ConcurrentDictionary<string, SRClientBase>(watcher);
        var server = new RecordingServer(clients);
        var session = new FakeSession(server, Here);
        server.Attach(session);
        var client = Describe("Pilot");

        var seenBeforeItWasThere = Guid.Empty;
        watcher.Look = () =>
        {
            if (clients.Count == 0) seenBeforeItWasThere = client.ClientSession;
        };

        // handed over as it is, so that the object in the list is the one looked at
        server.HandleMessage(session, new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.SYNC,
            Version = UpdaterChecker.MINIMUM_PROTOCOL_VERSION,
            Client = client
        });

        Assert.IsTrue(clients.ContainsKey(client.ClientGuid));
        Assert.AreEqual(session.Id, seenBeforeItWasThere);
    }
}
