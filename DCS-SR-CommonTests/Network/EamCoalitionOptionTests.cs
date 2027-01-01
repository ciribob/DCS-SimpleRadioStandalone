using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings.Setting;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Network;

/// <summary>EAM_COALITION_FROM_PASSWORD_ONLY: off, the client says its coalition; on, only the password does.</summary>
[TestClass]
public class EamCoalitionOptionTests : ServerTestBase
{
    private int Coalition => Clients[GuidOf("Pilot")].Coalition;

    private void Set(bool eam, bool option)
    {
        Settings.SetGeneralSetting(ServerSettingsKeys.EXTERNAL_AWACS_MODE, eam);
        Settings.SetGeneralSetting(ServerSettingsKeys.EAM_COALITION_FROM_PASSWORD_ONLY, option);
    }

    private void Password(FakeSession session, string password)
    {
        Send(session, NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_PASSWORD, Describe("Pilot"), password);
    }

    private void Claim(FakeSession session, NetworkMessage.MessageType type, int coalition)
    {
        Send(session, type, Describe("Pilot", coalition));
    }

    [TestMethod]
    public void OffTheClientSaysItsCoalition()
    {
        Set(true, false);
        var pilot = Connect(Here, "Pilot", 2);
        Assert.AreEqual(2, Coalition);

        Password(pilot, RedPassword);
        Claim(pilot, NetworkMessage.MessageType.RADIO_UPDATE, 2);

        Assert.AreEqual(2, Coalition);
    }

    [TestMethod]
    public void WithoutExternalAwacsModeTheOptionDoesNothing()
    {
        Set(false, true);

        Connect(Here, "Pilot", 2);

        Assert.AreEqual(2, Coalition);
    }

    [TestMethod]
    public void OnAClientWithoutAPasswordIsInNoCoalition()
    {
        Set(true, true);
        var pilot = Connect(Here, "Pilot", 2);
        Assert.AreEqual(0, Coalition);

        foreach (var type in new[]
                 {
                     NetworkMessage.MessageType.UPDATE, NetworkMessage.MessageType.RADIO_UPDATE,
                     NetworkMessage.MessageType.SYNC
                 })
        {
            Claim(pilot, type, 2);
            Assert.AreEqual(0, Coalition, type.ToString());
        }

        Password(pilot, "wrong");
        Claim(pilot, NetworkMessage.MessageType.RADIO_UPDATE, 2);
        Assert.AreEqual(0, Coalition);
    }

    [TestMethod]
    public void OnThePasswordDecidesAndTheClientCannotChangeIt()
    {
        Set(true, true);
        var watcher = Connect(Here, "Watcher");
        var pilot = Connect(Here, "Pilot");

        Password(pilot, BluePassword);
        Assert.AreEqual(2, Coalition);

        Claim(pilot, NetworkMessage.MessageType.RADIO_UPDATE, 1);
        Claim(pilot, NetworkMessage.MessageType.SYNC, 1);

        Assert.AreEqual(2, Coalition);
        Assert.AreEqual(2, watcher.Last(NetworkMessage.MessageType.RADIO_UPDATE).Client.Coalition);
    }

    [TestMethod]
    public void OnLeavingExternalAwacsModeLeavesTheCoalition()
    {
        Set(true, true);
        var watcher = Connect(Here, "Watcher");
        var pilot = Connect(Here, "Pilot");
        Password(pilot, BluePassword);

        Send(pilot, NetworkMessage.MessageType.EXTERNAL_AWACS_MODE_DISCONNECT, Describe("Pilot", 2));

        Assert.AreEqual(0, Coalition);
        Assert.AreEqual(0, watcher.Last(NetworkMessage.MessageType.RADIO_UPDATE).Client.Coalition);
        Claim(pilot, NetworkMessage.MessageType.RADIO_UPDATE, 2);
        Assert.AreEqual(0, Coalition);
    }
}
