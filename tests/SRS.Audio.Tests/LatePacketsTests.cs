using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Audio.Receiving;

namespace SRS.Audio.Tests;

/// <summary>What the jitter buffer does about packets that are late or lost, on a simulated clock.</summary>
[TestClass]
public class LatePacketsTests
{
    private const int Packets = 100; // 4 s
    private static readonly List<byte[]> Voice = Voices.Tone(Packets * 3);

    [TestMethod]
    [DataRow(10)] // most sound devices
    [DataRow(40)]
    public void NothingIsLostWithoutTrouble(int read)
    {
        var heard = Play(read, _ => 0);
        Assert.AreEqual(4000, heard.Milliseconds);
        Assert.IsEmpty(heard.Silences);
    }

    /// <summary>With 10 ms at a time, one lost packet used to cost 240 ms.</summary>
    [TestMethod]
    [DataRow(10)]
    [DataRow(40)]
    public void ALostPacketCostsOnlyItself(int read)
    {
        var heard = Play(read, _ => 0, packet => packet == 50);
        CollectionAssert.AreEqual(new[] { 40 }, heard.Silences);
        Assert.AreEqual(3960, heard.Milliseconds);
    }

    [TestMethod]
    public void OpusMakesUpForALostPacketIfTheNextIsThere()
    {
        // packets wait here after a hiccup, so there is time to notice
        var heard = Play(10, packet => Hiccup(packet - 5, 100), packet => packet == 50);
        CollectionAssert.AreEqual(new[] { 100 }, heard.Silences, "only the hiccup");
        Assert.AreEqual(4040, heard.Milliseconds, "and 40 ms made up after it");
    }

    [TestMethod]
    [DataRow(150, 190)] // a short pause gets a little longer
    [DataRow(2000, 2000)]
    public void NothingIsLostBetweenTransmissions(int pause, int heardPause)
    {
        var heard = Play(10, packet => packet < 50 ? 0 : pause);
        CollectionAssert.AreEqual(new[] { heardPause }, heard.Silences);
        Assert.AreEqual(4000, heard.Milliseconds);
    }

    [TestMethod]
    public void WhatComesLateIsStillPlayed()
    {
        var heard = Play(10, packet => Hiccup(packet - 50, 120));
        CollectionAssert.AreEqual(new[] { 120 }, heard.Silences);
        Assert.AreEqual(4000, heard.Milliseconds);
    }

    [TestMethod]
    public void PacketsAreSorted()
    {
        // every other one overtakes the one before it
        var heard = Play(10, packet => packet < 5 ? 0 : packet % 2 == 1 ? 60 : 0);
        Assert.IsGreaterThan(3800, heard.Milliseconds);
        Assert.IsLessThan(3, heard.Silences.Count);
    }

    [TestMethod]
    public void SomebodyWhoStartsCountingAgainIsHeard()
    {
        var heard = Play(10, packet => packet < 50 ? 0 : 1000, number: packet => packet < 50 ? packet + 5000 : packet - 49);
        CollectionAssert.AreEqual(new[] { 1000 }, heard.Silences);
        Assert.AreEqual(4960, heard.Milliseconds, "about a second is made up at the end");
    }

    /// <summary>One packet is late, and the ones behind it wait for it.</summary>
    private static double Hiccup(int packet, int milliseconds)
    {
        return packet < 0 ? 0 : Math.Max(0, milliseconds - packet * 40);
    }

    private static Heard Play(int read, Func<int, double> late, Func<int, bool> lost = null, Func<int, int> number = null)
    {
        using var buffer = new VoiceJitterBuffer();
        var arrivals = Enumerable.Range(0, Packets).Where(packet => lost?.Invoke(packet) != true)
            .Select(packet => (At: 40 * packet + late(packet), Packet: packet)).OrderBy(arrival => arrival.At).ToList();
        var silences = new List<int>();
        var heard = 0;
        var silent = 0;
        var next = 0;
        for (var now = 0; now < arrivals[^1].At + 1000; now += read)
        {
            for (; next < arrivals.Count && arrivals[next].At <= now; next++)
            {
                var packet = arrivals[next].Packet;
                buffer.AddSamples(new ClientAudio
                {
                    PacketNumber = (ulong)(number?.Invoke(packet) ?? packet + 1), EncodedAudio = Voice[packet],
                    Receivers = []
                });
            }

            using var frame = buffer.Read(TimeSpan.FromMilliseconds(read));
            var milliseconds = frame.Voice.Length / 48;
            heard += milliseconds;
            silent += read - milliseconds;
            if (milliseconds == 0 || silent == 0) continue;
            if (heard > milliseconds) silences.Add(silent);
            silent = 0;
        }

        return new Heard(heard, silences);
    }

    /// <param name="Silences">Between the first and the last sound, in ms.</param>
    private sealed record Heard(int Milliseconds, List<int> Silences);
}
