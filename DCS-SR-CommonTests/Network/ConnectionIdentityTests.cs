using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>A connection speaks for one client, and a gateway only for the units it carries.</summary>
[TestClass]
public class ConnectionIdentityTests : ServerTestBase
{
    [TestInitialize]
    public void Eam()
    {
        Settings.SetGeneralSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE, true);
    }

    [TestMethod]
    public void AConnectionCannotActForASecondClient()
    {
        var pilot = Connect(Here, "Pilot");
        Send(pilot, NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_PASSWORD, Describe("Pilot"), BluePassword);
        var other = Connect(Here, "Other");

        Send(other, NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_DISCONNECT, Describe("Pilot"));
        Send(other, NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_PASSWORD, Describe("Pilot"), RedPassword);

        Assert.AreEqual(2, Clients[GuidOf("Pilot")].Coalition);
        Assert.AreEqual("Pilot", Clients[GuidOf("Pilot")].Name);
    }

    [TestMethod]
    public void NorRegisterASecondClient()
    {
        var pilot = Connect(Here, "Pilot");

        Send(pilot, NetworkMessage.MessageType.SYNC, Describe("Second"));

        Assert.IsFalse(Clients.ContainsKey(GuidOf("Second")));
        Assert.AreEqual(1, Clients.Count);
    }

    [TestMethod]
    public void AGatewayCannotChangeOrRemoveAConnectedClient()
    {
        Connect(Here, "Pilot");
        var gateway = Connect(Elsewhere, "Gateway");
        var forged = Describe("Pilot", 1);
        forged.Name = "Renamed";

        Send(gateway, NetworkMessage.MessageType.GATEWAY_CLIENT_METADATA_UPDATE, forged);
        Send(gateway, NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE, forged);
        Send(gateway, NetworkMessage.MessageType.GATEWAY_CLIENT_DISCONNECT, forged);
        Server.HandleDisconnect(gateway);

        Assert.AreEqual("Pilot", Clients[GuidOf("Pilot")].Name);
        Assert.AreEqual(0, Clients[GuidOf("Pilot")].Coalition);
    }

    [TestMethod]
    public void AClientCannotChangeOrRemoveItselfWithGatewayMessages()
    {
        Settings.SetGeneralSetting(ServerSettingsKeys.EAM_COALITION_FROM_PASSWORD_ONLY, true);
        var pilot = Connect(Elsewhere, "Pilot");
        var forged = Describe("Pilot", 1);
        forged.Name = "Renamed";

        // gateway messages do not go through the coalition rule: they must not be a way round it
        Send(pilot, NetworkMessage.MessageType.GATEWAY_CLIENT_METADATA_UPDATE, forged);
        Send(pilot, NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE, forged);
        Send(pilot, NetworkMessage.MessageType.GATEWAY_CLIENT_DISCONNECT, forged);

        Assert.AreEqual("Pilot", Clients[GuidOf("Pilot")].Name);
        Assert.AreEqual(0, Clients[GuidOf("Pilot")].Coalition);
    }

    [TestMethod]
    public void AGatewayStillAddsChangesAndRemovesItsUnits()
    {
        var gateway = Connect(Elsewhere, "Gateway");
        var unit = Describe("Unit", 1);
        unit.GatewayClient = true;

        Send(gateway, NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE, unit);
        unit.Name = "Renamed";
        Send(gateway, NetworkMessage.MessageType.GATEWAY_CLIENT_METADATA_UPDATE, unit);

        Assert.AreEqual("Renamed", Clients[GuidOf("Unit")].Name);

        Send(gateway, NetworkMessage.MessageType.GATEWAY_CLIENT_DISCONNECT, unit);
        Assert.IsFalse(Clients.ContainsKey(GuidOf("Unit")));

        Send(gateway, NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE, unit);
        Server.HandleDisconnect(gateway);
        Assert.IsFalse(Clients.ContainsKey(GuidOf("Unit")));
        Assert.IsFalse(Clients.ContainsKey(GuidOf("Gateway")));
    }

    [TestMethod]
    public void RemovingAUnitThatIsNotThereRegistersNothing()
    {
        var gateway = Connect(Here, "Gateway");

        Send(gateway, NetworkMessage.MessageType.GATEWAY_CLIENT_DISCONNECT, Describe("Gone"));
        Server.HandleDisconnect(gateway);

        Assert.AreEqual(0, Clients.Count);
    }
}
