using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.Wave;
using SRS.Audio.Effects;
using SRS.Audio.Receiving;
using SRS.Audio.ThirdParty.Speex;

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
        var buffer = new VoiceJitterBuffer(new WaveFormat(48000, 1));
        buffer.AddSamples(Packet(1));
        buffer.Read(1920);
        buffer.AddSamples(Packet(1_000_000_000_000));

        var time = Stopwatch.StartNew();
        var heard = Enumerable.Range(0, 50).Any(_ => buffer.Read(1920).PCMAudioLength > 0);
        Assert.IsTrue(heard, "it plays, however far away it is");
        Assert.IsLessThan(3000, time.ElapsedMilliseconds);
    }

    private static JitterBufferAudio Packet(ulong number)
    {
        return new JitterBufferAudio { Audio = Enumerable.Repeat(0.5f, 1920).ToArray(), PacketNumber = number };
    }
}
