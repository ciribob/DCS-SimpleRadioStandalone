using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.Wave;
using SRS.Audio.Effects;
using SRS.Audio.Receiving;

namespace SRS.Audio.Tests;

/// <summary>What another player's program sends reaches the audio code, and it can be anything.</summary>
[TestClass]
public class HostilePlayersTests
{
    [TestMethod]
    public void ACockpitSoundIsOnlyEverAFileInItsFolder() // was known bug #228
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "AudioEffects", "Ambient");
        var known = "test-cockpit"; // these tests have no sounds of their own
        Directory.CreateDirectory(folder);
        using (var file = new WaveFileWriter(Path.Combine(folder, known + ".wav"), new WaveFormat(48000, 16, 1)))
            file.WriteSamples(Enumerable.Repeat(0.5f, 4800).ToArray(), 0, 4800);

        var library = new AudioEffectLibrary();
        Assert.IsNotNull(library.GetAmbientEffect(known).AudioEffectFloat, "a real one");

        var elsewhere = Path.Combine(Path.GetTempPath(), "srs-" + Guid.NewGuid().ToString("N"));
        File.Copy(Path.Combine(folder, known + ".wav"), elsewhere + ".wav");
        try
        {
            foreach (var name in new[] { elsewhere, elsewhere.Replace('\\', '/'), @"\\localhost\share\x", "C:x", "..", "" })
                Assert.IsNull(library.GetAmbientEffect(name).AudioEffectFloat, name);

            // what is left of a name still counts
            foreach (var name in new[] { "/" + known, @"\\" + known, "TEST-cockpit" })
                Assert.IsNotNull(library.GetAmbientEffect(name).AudioEffectFloat, name);
        }
        finally
        {
            File.Delete(elsewhere + ".wav");
            File.Delete(Path.Combine(folder, known + ".wav"));
        }
    }

    [TestMethod]
    public void AJumpInThePacketNumbersDoesNotStopTheSound() // was known bug #229
    {
        using var buffer = new VoiceJitterBuffer();
        buffer.AddSamples(Packet(1, Voices.Tone(1)[0]));
        buffer.Read(Frame).Dispose();
        buffer.AddSamples(Packet(1_000_000_000_000, Voices.Tone(1)[0]));

        using var next = buffer.Read(Frame);
        Assert.AreEqual(1920, next.Voice.Length, "it plays at once, however far away it is");
        Assert.IsTrue(next.Voice.Span.ToArray().Any(sample => Math.Abs(sample) > 0.01f));
        using var end = buffer.Read(Frame);
        Assert.AreEqual(0, end.Voice.Length);
    }

    [TestMethod]
    public void ABrokenPacketIsSkipped()
    {
        // nothing, and something that says it is two frames of 20 ms, but isn't
        foreach (var broken in new byte[][] { [], [0x4B, 0xFF, 0xFF, 0xFF] })
        {
            using var buffer = new VoiceJitterBuffer();
            buffer.AddSamples(Packet(1, broken));
            for (var i = 0; i < 50; i++) buffer.Read(TimeSpan.FromMilliseconds(10)).Dispose();

            buffer.AddSamples(Packet(2, Voices.Tone(1)[0]));
            using var next = buffer.Read(Frame);
            Assert.AreEqual(1920, next.Voice.Length, "the next one plays");
        }
    }

    private static readonly TimeSpan Frame = TimeSpan.FromMilliseconds(40);

    private static ClientAudio Packet(ulong number, byte[] opus)
    {
        return new ClientAudio { EncodedAudio = opus, PacketNumber = number, Receivers = [] };
    }
}
