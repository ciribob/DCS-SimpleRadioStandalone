using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios;
using SRS.Radios.State;

namespace SRS.Client.Tests.Radios;

/// <summary>
///     The desktop client's receive decision: which of our radios hear a voice packet, and in which order.
/// </summary>
[TestClass]
public class ReceiveDecisionTests
{
    private static readonly ReceiveSettings Open = new(new List<double>(), false, false, false, _ => Sensitivity);
    private static readonly ReceiveSettings Realistic = new(new List<double>(), false, true, true, _ => Sensitivity);
    private const double Sensitivity = -95.7; // that of an ARC-210

    private static readonly LatLngPosition Batumi = new() { lat = 41.6, lng = 41.6, alt = 1000 };
    private static readonly LatLngPosition Kutaisi = new() { lat = 42.18, lng = 42.48, alt = 1000 }; // ~95 km
    private static readonly LatLngPosition FarAway = new() { lat = 10, lng = 10, alt = 1000 }; // thousands of km

    private static PlayerRadios Radios(params (double freq, Modulation mod)[] radios)
    {
        var info = new PlayerRadios { unitId = 100, selected = 1 };
        for (var i = 0; i < radios.Length; i++)
        {
            info.radios[i + 1].freq = radios[i].freq;
            info.radios[i + 1].modulation = radios[i].mod;
        }

        return info;
    }

    private static UDPVoicePacket Packet(double freq, Modulation mod, byte enc = 0, uint unitId = 200)
    {
        return Packet(new[] { freq }, new[] { mod }, new[] { enc }, unitId);
    }

    private static UDPVoicePacket Packet(double[] freqs, Modulation[] mods, byte[] encs, uint unitId = 200)
    {
        return new UDPVoicePacket
        {
            Frequencies = freqs, Modulations = mods.Select(m => (byte)m).ToArray(), Encryptions = encs,
            UnitId = unitId,
        };
    }

    private static Transmitter Transmitter(LatLngPosition at, bool visible = true, GroundPath? hills = null)
    {
        return new Transmitter(at, visible, hills == null ? null : new TerrainLineOfSight(hills, 0, null, null));
    }

    private static List<RadioReceivingPriority> Hear(Transmitter transmitter, ReceiveSettings settings, double freq = 251e6)
    {
        return ReceiveDecision.Decide(Packet(freq, Modulation.AM), Radios((freq, Modulation.AM)), High(Batumi), transmitter,
            NoneBlocked, settings);
    }

    private static List<int> NoneBlocked => new();

    [TestMethod]
    public void TunedRadioHears()
    {
        var result = ReceiveDecision.Decide(Packet(251e6, Modulation.AM), Radios((251e6, Modulation.AM)), Batumi,
            null, NoneBlocked, Open);

        Assert.AreEqual(1, result.Count);
        Assert.AreEqual(1, result[0].ReceivingState.ReceivedOn);
        Assert.IsTrue(result[0].Decryptable);
        Assert.AreEqual(251e6, result[0].Frequency);
    }

    [TestMethod]
    public void UntunedRadioDoesNotHear()
    {
        Assert.AreEqual(0, ReceiveDecision.Decide(Packet(252e6, Modulation.AM), Radios((251e6, Modulation.AM)),
            Batumi, null, NoneBlocked, Open).Count);
    }

    [TestMethod]
    public void UnknownTransmitterIsNotHeardWhenLineOfSightIsOn()
    {
        Assert.AreEqual(0, ReceiveDecision.Decide(Packet(251e6, Modulation.AM), Radios((251e6, Modulation.AM)),
            Batumi, null, NoneBlocked, Realistic).Count);
    }

    [TestMethod]
    public void UnknownTransmitterIsHeardWhenOnlyDistanceIsOn()
    {
        var distanceOnly = Open with { DistanceEnabled = true };
        // InRange also returns false for an unknown transmitter
        Assert.AreEqual(0, ReceiveDecision.Decide(Packet(251e6, Modulation.AM), Radios((251e6, Modulation.AM)),
            Batumi, null, NoneBlocked, distanceOnly).Count);
    }

    [TestMethod]
    public void HillsWeakenTheSignalUntilNothingIsLeft()
    {
        double? Power(GroundPath? hills)
        {
            return Hear(Transmitter(High(Kutaisi), hills: hills), Realistic).SingleOrDefault()?.ReceivedPowerDbm;
        }

        var clear = Power(null);
        Assert.IsTrue(clear is > Sensitivity and < 0);
        // a small ridge costs something, a mountain everything
        var ridge = Power(new GroundPath(0.1, 5000, 5000, 0));
        Assert.IsTrue(ridge < clear - 6 && ridge > Sensitivity, $"{ridge} instead of {clear}");
        Assert.IsNull(Power(new GroundPath(30, 5000, 5000, 0)));
        // lower frequencies get round it better
        var mountain = Transmitter(High(Kutaisi), hills: new GroundPath(4, 5000, 5000, 0));
        Assert.IsGreaterThan(Hear(mountain, Realistic).FirstOrDefault()?.ReceivedPowerDbm ?? -200,
            Hear(mountain, Realistic, 35e6).Single().ReceivedPowerDbm);
    }

    [TestMethod]
    public void WhatTheGameSawCountsWhereItLooked()
    {
        // they have moved out of range since, but the ground was only looked at from there
        var then = new TerrainLineOfSight(null, 0, High(Batumi), High(Kutaisi));
        Assert.HasCount(1, Hear(new Transmitter(FarAway, Terrain: then), Realistic));
        Assert.IsEmpty(Hear(new Transmitter(High(Kutaisi), Terrain: then with { TheirPosition = FarAway }), Realistic));
    }

    [TestMethod]
    public void AProgramThatCanOnlySayNoBlocks()
    {
        Assert.HasCount(1, Hear(Transmitter(High(Kutaisi)), Realistic));
        Assert.IsEmpty(Hear(Transmitter(High(Kutaisi), false), Realistic));
        Assert.HasCount(1, Hear(Transmitter(High(Kutaisi), false), Realistic with { LineOfSightEnabled = false }));
    }

    [TestMethod]
    public void ABetterReceiverHearsMore()
    {
        var far = new LatLngPosition { lat = 41.6, lng = 46, alt = 10000 }; // 365 km
        var distanceOnly = Realistic with { LineOfSightEnabled = false };
        Assert.HasCount(1, Hear(Transmitter(far), distanceOnly));
        Assert.IsEmpty(Hear(Transmitter(far), distanceOnly with { SensitivityOf = _ => -85 }));
    }

    [TestMethod]
    public void NobodyAsksTheGameAboutThoseOutOfRange()
    {
        Assert.IsTrue(ReceiveDecision.MayBeInRange(Low(Batumi), Low(Kutaisi)));
        Assert.IsFalse(ReceiveDecision.MayBeInRange(High(Batumi), FarAway));
    }

    [TestMethod]
    public void TheEarthIsRound()
    {
        // both on the ground, a hundred km apart: DCS says there is no terrain in between, but they are behind the horizon
        var radios = Radios((251e6, Modulation.AM));
        var losOnly = Realistic with { DistanceEnabled = false };
        Assert.IsEmpty(ReceiveDecision.Decide(Packet(251e6, Modulation.AM), radios, Low(Batumi),
            Transmitter(Low(Kutaisi)), NoneBlocked, losOnly));
        Assert.HasCount(1, ReceiveDecision.Decide(Packet(251e6, Modulation.AM), radios, High(Batumi),
            Transmitter(High(Kutaisi)), NoneBlocked, losOnly));
    }

    private static LatLngPosition Low(LatLngPosition position)
    {
        return new LatLngPosition { lat = position.lat, lng = position.lng, alt = 5 };
    }

    private static LatLngPosition High(LatLngPosition position)
    {
        return new LatLngPosition { lat = position.lat, lng = position.lng, alt = 5000 };
    }

    [TestMethod]
    public void OutOfRangeIsNotHeard()
    {
        Assert.AreEqual(0, ReceiveDecision.Decide(Packet(251e6, Modulation.AM), Radios((251e6, Modulation.AM)),
            Batumi, Transmitter(FarAway), NoneBlocked, Realistic).Count);
    }

    [TestMethod]
    public void MissingPositionsSkipLineOfSightAndRange()
    {
        var noPosition = new LatLngPosition();
        Assert.AreEqual(1, ReceiveDecision.Decide(Packet(251e6, Modulation.AM), Radios((251e6, Modulation.AM)),
            noPosition, Transmitter(FarAway, false), NoneBlocked, Realistic).Count);
    }

    [TestMethod]
    public void HfAmIgnoresLineOfSightButNotRange()
    {
        var hf = 5e6;
        var result = ReceiveDecision.Decide(Packet(hf, Modulation.AM), Radios((hf, Modulation.AM)), Batumi,
            Transmitter(Kutaisi, false), NoneBlocked, Realistic);
        Assert.AreEqual(1, result.Count);
    }

    [TestMethod]
    public void HfOnlySkipsLineOfSightForItself() // was known bug #28
    {
        // the sender transmits on HF and VHF at once; terrain blocks only the VHF
        var packet = Packet(new[] { 5e6, 251e6 }, new[] { Modulation.AM, Modulation.AM }, new byte[] { 0, 0 });
        var result = ReceiveDecision.Decide(packet, Radios((251e6, Modulation.AM), (5e6, Modulation.AM)), Batumi,
            Transmitter(Kutaisi, false), NoneBlocked, Realistic);

        Assert.AreEqual(1, result.Count);
        Assert.AreEqual(5e6, result[0].Frequency);
    }

    [TestMethod]
    public void GlobalFrequencyIgnoresLineOfSightRangeAndEncryption()
    {
        var settings = Realistic with { GlobalFrequencies = new List<double> { 248.22e6 } };
        var packet = Packet(248.22e6, Modulation.AM, enc: 7);

        var result = ReceiveDecision.Decide(packet, Radios((248.22e6, Modulation.AM)), Batumi, null, NoneBlocked,
            settings);

        Assert.AreEqual(1, result.Count);
        Assert.AreEqual(0, result[0].Encryption);
        Assert.AreEqual(0, packet.Encryptions[0], "encryption is cleared in the packet itself");
    }

    [TestMethod]
    public void IntercomIgnoresLineOfSightAndRange()
    {
        var radios = Radios();
        radios.radios[0].modulation = Modulation.INTERCOM;
        radios.radios[0].freq = 100;
        var result = ReceiveDecision.Decide(Packet(100, Modulation.INTERCOM, unitId: 100), radios, Batumi, null,
            NoneBlocked, Realistic);
        Assert.AreEqual(1, result.Count);
        Assert.AreEqual(0, result[0].ReceivingState.ReceivedOn);
    }

    [TestMethod]
    public void MidsIgnoresLineOfSightAndRange()
    {
        var mids = 1030e6;
        var result = ReceiveDecision.Decide(Packet(mids, Modulation.MIDS), Radios((mids, Modulation.MIDS)), Batumi,
            Transmitter(FarAway, false), NoneBlocked, Realistic);
        Assert.AreEqual(1, result.Count);
    }

    [TestMethod]
    public void MidsIsStillHeardWhileTransmittingOnIt() // as in 2.5.0.0, bug #169
    {
        var mids = 1030.1e6;
        var radios = Radios((mids, Modulation.MIDS));
        var blocked = ReceiveDecision.BlockedRadios(radios, true, true);

        Assert.AreEqual(1, ReceiveDecision.Decide(Packet(mids, Modulation.MIDS), radios, Batumi, null, blocked,
            Realistic).Count);
    }

    [TestMethod]
    public void BlockedRadioDoesNotHear()
    {
        Assert.AreEqual(0, ReceiveDecision.Decide(Packet(251e6, Modulation.AM), Radios((251e6, Modulation.AM)),
            Batumi, null, new List<int> { 1 }, Open).Count);
    }

    [TestMethod]
    [DataRow(3, 1f, 1f, 3, DisplayName = "selected wins")]
    [DataRow(3, 1f, 0f, 3, DisplayName = "selected wins even when muted")]
    [DataRow(2, 0f, 1f, 3, DisplayName = "then an audible one")]
    [DataRow(2, 1f, 1f, 1, DisplayName = "then the lowest numbered")]
    public void TwoOfOurRadiosOnOneFrequency(int selected, float volume1, float volume3, int expected) // was bug #30
    {
        var radios = Radios((251e6, Modulation.AM), (30e6, Modulation.FM), (251e6, Modulation.AM));
        radios.selected = (short)selected;
        radios.radios[1].volume = volume1;
        radios.radios[3].volume = volume3;

        var result = ReceiveDecision.Decide(Packet(251e6, Modulation.AM), radios, Batumi, null, NoneBlocked, Open);

        Assert.AreEqual(1, result.Count);
        Assert.AreEqual(expected, result[0].ReceivingState.ReceivedOn);
    }

    [TestMethod]
    public void SelectedRadioThatCannotReceiveDoesNotWin()
    {
        var radios = Radios((251e6, Modulation.AM), (30e6, Modulation.FM), (251e6, Modulation.AM));
        radios.selected = 3;

        var blocked = ReceiveDecision.Decide(Packet(251e6, Modulation.AM), radios, Batumi, null,
            new List<int> { 3 }, Open);
        Assert.AreEqual(1, blocked[0].ReceivingState.ReceivedOn);

        radios.radios[3].enc = true;
        radios.radios[3].encKey = 7;
        var wrongKey = ReceiveDecision.Decide(Packet(251e6, Modulation.AM), radios, Batumi, null, NoneBlocked,
            Open with { StrictEncryption = true });
        Assert.AreEqual(1, wrongKey[0].ReceivingState.ReceivedOn);
    }

    [TestMethod]
    public void GuardNeedsTheRadiosModulationAndAnUnblockedRadio() // was bug #10
    {
        var radios = Radios((251e6, Modulation.AM));
        radios.radios[1].secFreq = 243e6;

        var heard = ReceiveDecision.Decide(Packet(243e6, Modulation.AM), radios, Batumi, null, NoneBlocked, Open);
        Assert.IsTrue(heard.Single().ReceivingState.IsSecondary);
        Assert.AreEqual(0, ReceiveDecision.Decide(Packet(243e6, Modulation.FM), radios, Batumi, null, NoneBlocked,
            Open).Count);
        Assert.AreEqual(0, ReceiveDecision.Decide(Packet(243e6, Modulation.AM), radios, Batumi, null,
            new List<int> { 1 }, Open).Count);
    }
    [TestMethod]
    public void CompareOrdersDecryptableThenSelectedThenVolume()
    {
        RadioReceivingPriority P(int on, bool decryptable, float volume)
        {
            return new RadioReceivingPriority
            {
                Decryptable = decryptable, ReceivingRadio = new Radio { volume = volume },
                ReceivingState = new RadioReceivingState { ReceivedOn = on },
            };
        }

        var list = new List<RadioReceivingPriority>
        {
            P(1, false, 1), P(2, true, 0), P(3, false, 1), P(4, true, 1),
        };
        list.Sort((x, y) => ReceiveDecision.Compare(x, y, 3));

        // decryptable 16, selected 8, volume 4: r4=20, r2=16, r3=12, r1=4
        CollectionAssert.AreEqual(new[] { 4, 2, 3, 1 }, list.Select(p => p.ReceivingState.ReceivedOn).ToArray());
    }

    [TestMethod]
    public void BlockedRadiosOnlyWhenTransmittingWithRealisticTx()
    {
        var radios = Radios((251e6, Modulation.AM), (30e6, Modulation.FM), (300e6, Modulation.SATCOM));

        CollectionAssert.AreEqual(new int[0], ReceiveDecision.BlockedRadios(radios, true, false), "setting off");
        CollectionAssert.AreEqual(new int[0], ReceiveDecision.BlockedRadios(radios, false, true), "not transmitting");
        CollectionAssert.AreEqual(new[] { 1 }, ReceiveDecision.BlockedRadios(radios, true, true));

        radios.selected = 3;
        CollectionAssert.AreEqual(new int[0], ReceiveDecision.BlockedRadios(radios, true, true), "SATCOM doesn't block");

        radios.selected = 2;
        CollectionAssert.AreEqual(new[] { 2 }, ReceiveDecision.BlockedRadios(radios, true, true));
    }

    [TestMethod]
    public void EveryHalfDuplexRadioBlocksWhileTransmitting() // was bug #29
    {
        var radios = Radios((251e6, Modulation.AM), (30e6, Modulation.FM), (300e6, Modulation.HAVEQUICK),
            (1030e6, Modulation.MIDS));
        radios.simultaneousTransmission = true;
        foreach (var r in radios.radios) r.simul = true;

        // the same rule whether the radio is selected or transmitting simultaneously
        CollectionAssert.AreEqual(new[] { 1, 2, 3, 4 }, ReceiveDecision.BlockedRadios(radios, true, true));

        radios.simultaneousTransmission = false;
        radios.selected = 3;
        CollectionAssert.AreEqual(new[] { 3 }, ReceiveDecision.BlockedRadios(radios, true, true));
        radios.selected = 4;
        CollectionAssert.AreEqual(new[] { 4 }, ReceiveDecision.BlockedRadios(radios, true, true));
    }

    [TestMethod]
    public void NoSelectedRadioBlocksNothing() // was bug #66
    {
        var radios = Radios((251e6, Modulation.AM), (30e6, Modulation.FM));
        radios.selected = -1;

        CollectionAssert.AreEqual(new int[0], ReceiveDecision.BlockedRadios(radios, true, true));

        radios.simultaneousTransmission = true;
        radios.radios[2].simul = true;
        CollectionAssert.AreEqual(new[] { 2 }, ReceiveDecision.BlockedRadios(radios, true, true));
    }
}
