using System;
using System.Collections.Generic;
using System.Linq;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.Wave;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio;

/// <summary>What the jitter buffer does about packets that come late, on a simulated clock.</summary>
[TestClass]
public class CatchUpTests
{
    private const int Frame = 1920;
    private const int Packets = 750; // half a minute

    [TestMethod]
    [DataRow(10)]
    [DataRow(40)]
    public void TheDelayAfterAHiccupGoesAway(int read)
    {
        var steady = Play(Words(), _ => 0, read);
        var hiccup = Play(Words(), packet => Hiccup(packet - 50, 150), read);

        Assert.IsGreaterThan(steady.Delay(3) + 90, hiccup.Delay(3), "right after it");
        Assert.IsLessThan(steady.Delay(20) + 30, hiccup.Delay(20), "later");
        Assert.AreEqual(1, hiccup.Holes, "the hiccup itself");
    }

    [TestMethod]
    public void OnlyPausesGetShorter()
    {
        var words = Words();
        var played = Play(words, packet => Hiccup(packet - 50, 150), 10);
        var heard = played.Sound;

        Assert.IsLessThan(words.Length - 48 * 100, heard.Count(sample => sample != 0), "something was left out");
        Assert.AreEqual(words.Take(played.End).Count(IsLoud), heard.Count(IsLoud), 48 * 20, "but no words");
        // the loudest step within a word of 300 Hz is 0.012
        Assert.IsLessThan(0.02f, heard.Zip(heard.Skip(1), (a, b) => Math.Abs(a - b)).Order().SkipLast(4).Last(),
            "no clicks");
    }

    [TestMethod]
    public void WithoutAHiccupNothingChanges()
    {
        var words = Words();
        var heard = Play(words, _ => 0, 10).Sound.SkipWhile(sample => sample == 0).ToArray();
        CollectionAssert.AreEqual(words.SkipWhile(sample => sample == 0).Take(heard.Length - Frame).ToArray(),
            heard.Take(heard.Length - Frame).ToArray());
    }

    [TestMethod]
    public void SoundWithoutPausesStaysWhole()
    {
        var tone = Enumerable.Range(0, Packets * Frame).Select(Tone).ToArray();
        var played = Play(tone, packet => Hiccup(packet - 50, 150), 10);
        Assert.IsGreaterThan(150, played.Delay(20), "there is no good place to catch up");
        Assert.AreEqual(1, played.Holes);
    }

    [TestMethod]
    public void UnevenPacketsAreNotAReasonToHurry()
    {
        var holes = 0;
        for (var seed = 0; seed < 10; seed++)
        {
            var random = new Random(seed);
            var late = Enumerable.Range(0, Packets).Select(_ => random.NextDouble() * 120).ToArray();
            holes += Play(Words(), packet => late[packet], 10).Holes;
        }

        // 251 in 2.4.1.0
        Assert.IsLessThan(2, holes);
    }

    [TestMethod]
    public void ItLearnsThatAConnectionIsBad()
    {
        // every four seconds
        var played = Play(Words(), packet => Hiccup(packet % 100 - 50, 100), 10);
        Assert.IsInRange(1, 3, played.Holes);
    }

    [TestMethod]
    [DataRow(0, 1, 0, DisplayName = "nothing in reserve")]
    [DataRow(60, 1, 0, DisplayName = "something in reserve")]
    [DataRow(60, 5000, 0, DisplayName = "somebody who has talked before")] // was known bug #126
    [DataRow(0, 5000, 300, DisplayName = "after an encryption tone")]
    public void ALostPacketLeavesItsPlaceEmpty(int reserve, int first, int tone) // was known bug #85
    {
        // a tone, so that it doesn't catch up
        var sound = Enumerable.Range(0, Packets * Frame).Select(Tone).ToArray();
        var played = Play(sound, packet => Hiccup(packet - 5, reserve), 10,
            packet => packet >= 100 && packet % 50 == 0, first: first, pause: tone);

        Assert.AreEqual(played.Delay(3), played.Delay(27), 1, "it stays as late as it was");
        Assert.AreEqual(0, played.Holes, "the transmission goes on");
        // the tone itself has 0.012, and the start of the transmission 0.3
        Assert.IsLessThan(0.03f,
            played.Sound.Skip(48000).Zip(played.Sound.Skip(48001), (a, b) => Math.Abs(a - b)).Max(), "no clicks");
        var empty = played.Sound.Skip(48000).Count(sample => sample == 0) / 48;
        Assert.AreEqual(13 * 30, empty, 13 * 5, "40 ms, of which 10 fade out");
    }

    [TestMethod]
    public void ABreakIsNotALostPacket()
    {
        // the radio was on another frequency for two seconds
        var played = Play(Words(), _ => 0, 10, packet => packet is >= 100 and < 150);
        Assert.AreEqual(1, played.Holes);
        Assert.AreEqual(played.Delay(3), played.Delay(10), 11);
    }

    [TestMethod]
    public void SomebodyWhoSkipsNumbersLosesNothing()
    {
        var played = Play(Words(), _ => 0, 10, numbers: 2);
        Assert.AreEqual(0, played.Holes);
        var words = Words();
        // it takes a moment to notice: at most ten packets
        Assert.IsGreaterThan(words.SkipLast(48 * 900).Count(IsLoud), played.Sound.Count(IsLoud));
    }

    /// <summary>One packet is late, and the ones behind it wait for it.</summary>
    private static double Hiccup(int packet, int milliseconds)
    {
        return packet < 0 ? 0 : Math.Max(0, milliseconds - packet * 40);
    }

    /// <summary>300 ms of a tone, 200 ms of a very quiet one.</summary>
    private static float[] Words()
    {
        return Enumerable.Range(0, Packets * Frame).Select(i =>
        {
            var at = i % 24000 / 48.0;
            var volume = at < 300 ? Math.Min(1, Math.Min(at, 300 - at) / 20) : 0;
            return (float)(Tone(i) * Math.Max(volume, 0.002));
        }).ToArray();
    }

    private static float Tone(int i)
    {
        return (float)(0.3 * Math.Cos(2 * Math.PI * 300 * i / 48000));
    }

    private static bool IsLoud(float sample)
    {
        return Math.Abs(sample) > 0.03;
    }

    private static Played Play(float[] sound, Func<int, double> late, int read, Func<int, bool> lost = null,
        int numbers = 1, int first = 1, int pause = 0)
    {
        var buffer = new JitterBufferProviderInterface(new WaveFormat(48000, 1));
        var arrivals = Enumerable.Range(0, Packets).Where(packet => lost?.Invoke(packet) != true)
            .Select(packet => (At: 40 * packet + 1 + late(packet), Packet: packet))
            .OrderBy(arrival => arrival.At).ToList();
        var heard = new List<float>();
        var delays = new List<double>();
        var next = 0;
        var newest = 0;
        var holes = 0;
        var playing = false;
        for (var now = 0; now < 40 * Packets - 400; now += read)
        {
            for (; arrivals[next].At <= now; next++)
            {
                var packet = arrivals[next].Packet;
                newest = Math.Max(newest, packet);
                buffer.AddSamples(new JitterBufferAudio
                {
                    PacketNumber = (ulong)(packet * numbers + first),
                    Audio = sound[(packet * Frame)..((packet + 1) * Frame)]
                });
            }

            // the radio plays a tone first, and reads nothing
            if (now is > 0 && now <= pause)
            {
                heard.AddRange(new float[48 * read]);
                delays.Add(0);
                continue;
            }

            var count = 48 * read;
            ref var transmission = ref buffer.Read(count);
            for (var i = 0; i < count; i++)
                heard.Add(i < transmission.PCMAudioLength ? transmission.PCMMonoAudio[i] : 0);
            if (playing && transmission.PCMAudioLength < count) holes++;
            playing = transmission.PCMAudioLength == count;
            buffer.Dispose(ref transmission);
            // from when it was said to when it is heard
            delays.Add(now - 40.0 * newest + buffer.Waiting() / 48.0);
        }

        return new Played(heard, holes, (newest + 1) * Frame - (int)buffer.Waiting(),
            seconds => delays[seconds * 1000 / read]);
    }

    /// <param name="Holes">How often the sound ran out.</param>
    /// <param name="End">How much of the sound was played or left out.</param>
    /// <param name="Delay">In ms, after so many seconds.</param>
    private sealed record Played(List<float> Sound, int Holes, int End, Func<int, double> Delay);
}