using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>GATEWAY_LOCAL_ONLY: off, gateways work from anywhere; on, only from the server's own machine.</summary>
[TestClass]
public class GatewayLocalOnlyTests : ServerTestBase
{
    private void On()
    {
        Settings.SetGeneralSetting(ServerSettingsKeys.GATEWAY_LOCAL_ONLY, true);
    }

    private bool UnitAccepted(string address)
    {
        var gateway = Connect(address, "Gateway", gateway: true);
        Send(gateway, NetworkMessage.MessageType.GATEWAY_CLIENT_FULL_UPDATE, Describe("Unit"));
        return Clients.ContainsKey(GuidOf("Unit"));
    }

    [TestMethod]
    public void OffAGatewayOnAnotherMachineWorks()
    {
        Assert.IsTrue(UnitAccepted(Elsewhere));
        Assert.IsTrue(Clients[GuidOf("Gateway")].Gateway);
    }

    [TestMethod]
    public void OnAGatewayOnThisMachineWorks()
    {
        On();

        foreach (var address in new[] { Here, "127.3.2.1", "::1", "::ffff:127.0.0.1" })
        {
            Clients.Clear();
            Assert.IsTrue(UnitAccepted(address), address);
            Assert.IsTrue(Clients[GuidOf("Gateway")].Gateway, address);
        }
    }

    [TestMethod]
    public void OnAnotherMachineGetsNeitherTheFlagNorUnits()
    {
        On();

        Assert.IsFalse(UnitAccepted(Elsewhere));
        Assert.IsFalse(Clients[GuidOf("Gateway")].Gateway);
    }

    [TestMethod]
    public void OnTheFlagIsNotPassedOnToTheOthers()
    {
        On();
        var watcher = Connect(Here, "Watcher");

        Connect(Elsewhere, "Gateway", gateway: true);

        Assert.IsFalse(watcher.Last(NetworkMessage.MessageType.RADIO_UPDATE).Client.Gateway);
    }
}
