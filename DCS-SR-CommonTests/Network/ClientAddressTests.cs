using System.Net;
using System.Text;
using Caliburn.Micro;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Network.Server;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

[TestClass]
public class ClientAddressTests : ServerTestBase
{
    private UDPVoiceRouter Router => new(Clients, new EventAggregator());

    private static IPEndPoint From(string address, int port = 40000) => new(IPAddress.Parse(address), port);

    private static byte[] Ping(string name) => Encoding.ASCII.GetBytes(GuidOf(name));

    private static PendingPacket Voice(string name, IPEndPoint from)
    {
        var bytes = new byte[64];
        Encoding.ASCII.GetBytes(GuidOf(name)).CopyTo(bytes, bytes.Length - 22);
        return new PendingPacket { RawBytes = bytes, ReceivedFrom = from };
    }

    private static void TurnOn() => Settings.SetGeneralSetting(ServerSettingsKeys.CHECK_CLIENT_ADDRESS, true);

    [TestMethod]
    public void ByDefaultAnAddressIsNotCompared()
    {
        Connect(Here, "anna");

        Assert.IsTrue(Router.HandlePing(Ping("anna"), From(Elsewhere)));
        Assert.AreEqual(Elsewhere, Clients[GuidOf("anna")].VoipPort.Address.ToString());

        var second = Connect(Elsewhere, "anna");
        Assert.IsFalse(second.Dropped);
    }

    [TestMethod]
    public void WhenOnVoiceFromAnotherAddressIsNotTheClients()
    {
        Connect(Here, "anna");
        TurnOn();
        var router = Router;

        Assert.IsTrue(router.HandlePing(Ping("anna"), From(Here, 40001)), "another port is fine");
        Assert.IsFalse(router.HandlePing(Ping("anna"), From(Elsewhere)));
        Assert.IsNull(router.ResolveSender(Voice("anna", From(Elsewhere))));
        Assert.AreEqual(40001, Clients[GuidOf("anna")].VoipPort.Port, "audio still goes to the client");
        Assert.IsNotNull(router.ResolveSender(Voice("anna", From(Here, 40002))));
    }

    [TestMethod]
    public void AGuidTheServerDoesNotKnowIsStillAnswered()
    {
        TurnOn();

        Assert.IsTrue(Router.HandlePing(Ping("nobody"), From(Elsewhere)));
    }

    [TestMethod]
    public void WhenOnAnotherAddressCannotConnectAsAConnectedClient()
    {
        var first = Connect(Here, "anna", 2);
        TurnOn();

        var second = Connect(Elsewhere, "anna", 1);

        Assert.IsTrue(second.Dropped);
        Assert.IsFalse(first.Dropped);
        Assert.AreEqual(2, Clients[GuidOf("anna")].Coalition);
    }

    [TestMethod]
    public void WhenOnTheSameAddressCanConnectAgain()
    {
        TurnOn();
        Connect(Here, "anna");

        Assert.IsFalse(Connect(Here, "anna").Dropped);
    }

    [TestMethod]
    public void TheVoiceOfAGatewayUnitComesFromItsGateway()
    {
        TurnOn();
        var gateway = Connect(Here, "gateway", gateway: true);
        Send(gateway, NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE, Describe("unit"));

        Assert.IsNotNull(Router.ResolveSender(Voice("unit", From(Here))));
        Assert.IsNull(Router.ResolveSender(Voice("unit", From(Elsewhere))));
    }

    [TestMethod]
    public void TheSameMachineCanBeWrittenInTwoWays()
    {
        Assert.IsTrue(GatewayPolicy.SameMachine(IPAddress.Parse("::ffff:203.0.113.9"), IPAddress.Parse(Elsewhere)));
        Assert.IsTrue(GatewayPolicy.SameMachine(IPAddress.IPv6Loopback, IPAddress.Loopback));
        Assert.IsFalse(GatewayPolicy.SameMachine(null, null));
    }
}
