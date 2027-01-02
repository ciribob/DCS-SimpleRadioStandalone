using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Protocol.Player;
using SRS.Radios;
using SRS.Radios.State;

namespace SRS.Client.Tests.Radios;

/// <summary>Which radios send, for each combination of keys and radios.</summary>
[TestClass]
public class TransmitDecisionTests
{
    // radio 1 and 2 work, 3 can only receive, 4 is off, 0 is the intercom
    [TestMethod]
    [DataRow(1, false, false, false, false, "", -1, DisplayName = "No key")]
    [DataRow(1, true, false, false, false, "1", 1, DisplayName = "The selected radio")]
    [DataRow(3, true, false, false, false, "", -1, DisplayName = "One that can only receive")]
    [DataRow(4, true, false, false, false, "", -1, DisplayName = "One that is off")]
    [DataRow(-1, true, false, false, false, "", -1, DisplayName = "None selected")]
    [DataRow(1, false, true, false, false, "0", 0, DisplayName = "The intercom key")]
    [DataRow(1, true, true, false, false, "0", 0, DisplayName = "Both keys: the intercom")]
    [DataRow(1, false, false, true, true, "0", 0, DisplayName = "Hot mic, speaking")]
    [DataRow(1, false, false, true, false, "", 0, DisplayName = "Hot mic, silent")]
    [DataRow(1, true, false, true, true, "1", 1, DisplayName = "Hot mic, but on the radio")]
    [DataRow(0, false, false, true, true, "", -1, DisplayName = "Hot mic with the intercom selected")]
    public void TheRadiosThatSend(int selected, bool radioKey, bool intercomKey, bool hotMic, bool speaking, string expected,
        int shown)
    {
        var player = Player(selected);
        player.intercomHotMic = hotMic;

        var radios = TransmitDecision.Decide(player, radioKey, intercomKey, () => speaking, out var sendingOn);
        Assert.AreEqual(expected, string.Join(",", radios.Select(radio => player.radios.ToList().IndexOf(radio))));
        Assert.AreEqual(shown, sendingOn);
    }

    [TestMethod]
    [DataRow(1, true, "1,2", 1)]
    [DataRow(4, true, "2", 2)]
    [DataRow(0, false, "0", 0, DisplayName = "Without an aircraft, a selected intercom is only that")]
    [DataRow(0, true, "0,2", 0)]
    public void SeveralAtOnce(int selected, bool inAircraft, string expected, int shown)
    {
        var player = Player(selected);
        player.simultaneousTransmission = true;
        player.inAircraft = inAircraft;
        player.radios[2].simul = player.radios[3].simul = player.radios[4].simul = true;

        var radios = TransmitDecision.Decide(player, true, false, () => true, out var sendingOn);
        Assert.AreEqual(expected, string.Join(",", radios.Select(radio => player.radios.ToList().IndexOf(radio))));
        Assert.AreEqual(shown, sendingOn);
    }

    private static PlayerRadios Player(int selected)
    {
        var player = new PlayerRadios { selected = (short)selected };
        player.radios[0].modulation = Modulation.INTERCOM;
        for (var i = 1; i <= 3; i++)
        {
            player.radios[i].modulation = Modulation.AM;
            player.radios[i].freq = 250e6 + i * 1e6;
        }

        player.radios[3].rxOnly = true;
        return player;
    }
}
