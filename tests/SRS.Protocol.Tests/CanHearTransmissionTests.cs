using System.Collections.Generic;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace SRS.Protocol.Tests;

/// <summary>
///     Characterisation tests for the receive decision the server uses to route voice
///     (<see cref="PlayerRadioData.CanHearTransmission" />). The WPF client has a copy of the same logic
///     (PlayerRadios) and Mobile a diverged one; see known-bugs.md.
/// </summary>
[TestClass]
public class CanHearTransmissionTests
{
    private const uint MyUnit = 1000;

    private static PlayerRadioData Receiver()
    {
        var info = new PlayerRadioData { unitId = MyUnit };
        info.radios[0] = new RadioData { freq = 100, modulation = Modulation.INTERCOM };
        info.radios[1] = new RadioData { freq = 251e6, modulation = Modulation.AM, secFreq = 243e6 };
        info.radios[2] = new RadioData { freq = 30e6, modulation = Modulation.FM };
        info.radios[3] = new RadioData { freq = 264e6, modulation = Modulation.AM, enc = true, encKey = 7 };
        return info;
    }

    private static (RadioData radio, RadioReceivingState state, bool decryptable) Hear(PlayerRadioData rx,
        double freq, Modulation mod, byte key = 0, bool strict = false, uint sender = 2000,
        List<int> blocked = null)
    {
        var radio = rx.CanHearTransmission(freq, mod, key, strict, sender, blocked ?? new List<int>(),
            out var state, out var decryptable);
        return (radio, state, decryptable);
    }

    // ---- frequency and modulation ----

    [DataTestMethod]
    [DataRow(251e6, 1, DisplayName = "exact")]
    [DataRow(251e6 + 499, 1, DisplayName = "+499 Hz")]
    [DataRow(251e6 - 499, 1, DisplayName = "-499 Hz")]
    [DataRow(251e6 + 500, -1, DisplayName = "+500 Hz is out")]
    [DataRow(30e6 + 250, 2, DisplayName = "FM within tolerance")]
    [DataRow(252e6, -1, DisplayName = "other frequency")]
    public void FrequencyToleranceIsPlusMinus500Hz(double freq, int expectedRadio)
    {
        var mod = freq < 100e6 ? Modulation.FM : Modulation.AM;
        var (radio, state, _) = Hear(Receiver(), freq, mod);

        if (expectedRadio < 0)
        {
            Assert.IsNull(radio);
            Assert.IsNull(state);
        }
        else
        {
            Assert.IsNotNull(radio);
            Assert.AreEqual(expectedRadio, state.ReceivedOn);
            Assert.IsFalse(state.IsSecondary);
        }
    }

    [TestMethod]
    public void ModulationMustMatchOnTheMainFrequency()
    {
        Assert.IsNull(Hear(Receiver(), 251e6, Modulation.FM).radio);
        Assert.IsNull(Hear(Receiver(), 30e6, Modulation.AM).radio);
    }

    [TestMethod]
    public void DisabledTransmissionsAndRadiosNeverHear()
    {
        Assert.IsNull(Hear(Receiver(), 251e6, Modulation.DISABLED).radio);

        var rx = Receiver();
        rx.radios[1].modulation = Modulation.DISABLED;
        Assert.IsNull(Hear(rx, 251e6, Modulation.AM).radio);
    }

    [TestMethod]
    public void FrequenciesAt10kHzOrBelowAreIgnored()
    {
        // radios left at their default (freq 1) must not hear a transmission "on 1 Hz"
        var rx = Receiver();
        rx.radios[4] = new RadioData { freq = 10000, modulation = Modulation.AM };
        Assert.IsNull(Hear(rx, 10000, Modulation.AM).radio);
    }

    // ---- guard (secondary frequency) ----

    [TestMethod]
    public void GuardIsHeardAsSecondary()
    {
        var (radio, state, decryptable) = Hear(Receiver(), 243e6, Modulation.AM);

        Assert.IsNotNull(radio);
        Assert.AreEqual(1, state.ReceivedOn);
        Assert.IsTrue(state.IsSecondary);
        Assert.IsTrue(decryptable);
    }

    [TestMethod]
    public void GuardUsesTheRadiosModulation() // was known bug #10
    {
        Assert.IsNull(Hear(Receiver(), 243e6, Modulation.FM).radio);
    }

    [TestMethod]
    public void AHaveQuickRadioHearsAMOnGuard() // as the A-10C, A-10C II, F-5E and JF-17 report it
    {
        var rx = Receiver();
        rx.radios[1].modulation = Modulation.HAVEQUICK;
        Assert.IsTrue(Hear(rx, 243e6, Modulation.AM).state.IsSecondary);
        Assert.IsTrue(Hear(rx, 243e6, Modulation.HAVEQUICK).state.IsSecondary);
        Assert.IsNull(Hear(rx, 243e6, Modulation.FM).radio);
        Assert.IsNull(Hear(rx, 251e6, Modulation.AM).radio, "only on guard");
    }

    [TestMethod]
    public void BlockedRadioOnGuardIsOnlyABestMatch() // was known bug #10
    {
        var rx = Receiver();
        var blocked = new List<int> { 1 };
        Assert.AreEqual(1, Hear(rx, 243e6, Modulation.AM, blocked: blocked).state.ReceivedOn);

        // another radio on guard that isn't blocked wins
        rx.radios[4] = new RadioData { freq = 260e6, modulation = Modulation.AM, secFreq = 243e6 };
        Assert.AreEqual(4, Hear(rx, 243e6, Modulation.AM, blocked: blocked).state.ReceivedOn);
    }
    // ---- encryption ----

    [DataTestMethod]
    [DataRow((byte)7, false, true, DisplayName = "matching key")]
    [DataRow((byte)6, false, false, DisplayName = "wrong key")]
    [DataRow((byte)0, false, true, DisplayName = "clear, lenient server")]
    [DataRow((byte)0, true, false, DisplayName = "clear, strict server")]
    [DataRow((byte)7, true, true, DisplayName = "matching key, strict server")]
    public void EncryptedRadio(byte key, bool strict, bool expectDecryptable)
    {
        var (radio, state, decryptable) = Hear(Receiver(), 264e6, Modulation.AM, key, strict);

        // a matching frequency is always returned; decryptable says whether it can be understood
        Assert.IsNotNull(radio);
        Assert.AreEqual(3, state.ReceivedOn);
        Assert.AreEqual(expectDecryptable, decryptable);
    }

    [DataTestMethod]
    [DataRow((byte)0, false, true, DisplayName = "clear transmission")]
    [DataRow((byte)5, false, false, DisplayName = "encrypted transmission")]
    [DataRow((byte)5, true, false, DisplayName = "encrypted transmission, strict")]
    public void ClearRadio(byte key, bool strict, bool expectDecryptable)
    {
        var (radio, _, decryptable) = Hear(Receiver(), 251e6, Modulation.AM, key, strict);

        Assert.IsNotNull(radio);
        Assert.AreEqual(expectDecryptable, decryptable);
    }

    [TestMethod]
    public void ADecryptableRadioWinsOverAnEarlierUndecryptableOne()
    {
        var rx = Receiver();
        rx.radios[4] = new RadioData { freq = 264e6, modulation = Modulation.AM }; // same freq, no crypto

        // radio 3 has key 7 so can't decrypt a clear transmission under strict rules... but radio 4 can
        var (radio, state, decryptable) = Hear(rx, 264e6, Modulation.AM, 0, true);

        Assert.IsNotNull(radio);
        Assert.AreEqual(4, state.ReceivedOn);
        Assert.IsTrue(decryptable);
    }

    [TestMethod]
    public void BlockedRadioOnTheMainFrequencyIsOnlyABestMatch()
    {
        var (radio, state, decryptable) = Hear(Receiver(), 251e6, Modulation.AM, blocked: new List<int> { 1 });

        // the blocked radio comes back as the best match, with decryptable reflecting the key check
        Assert.IsNotNull(radio);
        Assert.AreEqual(1, state.ReceivedOn);
        Assert.IsTrue(decryptable);
    }

    // ---- intercom ----

    [TestMethod]
    public void IntercomIsHeardFromTheSameUnit()
    {
        var (radio, state, decryptable) = Hear(Receiver(), 100, Modulation.INTERCOM, sender: MyUnit);

        Assert.IsNotNull(radio);
        Assert.AreEqual(0, state.ReceivedOn);
        Assert.IsTrue(decryptable);
    }

    [TestMethod]
    public void IntercomIsNotHeardFromAnotherUnit()
    {
        Assert.IsNull(Hear(Receiver(), 100, Modulation.INTERCOM, sender: 2000).radio);
    }

    [TestMethod]
    public void IntercomIsHeardFromTheLinkedIntercomUnit()
    {
        var rx = Receiver();
        rx.radios[0].IntercomUnitId = 2000;

        Assert.IsNotNull(Hear(rx, 100, Modulation.INTERCOM, sender: 2000).radio);
    }

    [TestMethod]
    public void IntercomFromUnitZeroIsNeverHeard()
    {
        var rx = Receiver();
        rx.unitId = 0;

        Assert.IsNull(Hear(rx, 100, Modulation.INTERCOM, sender: 0).radio);
    }

    [TestMethod]
    public void IntercomIgnoresFrequencyAndEncryption()
    {
        Assert.IsNotNull(Hear(Receiver(), 123e6, Modulation.INTERCOM, key: 9, strict: true, sender: MyUnit).radio);
    }
}
