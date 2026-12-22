using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio;

/// <summary>What the radio effects do to a voice, with the built-in radio models.</summary>
[TestClass]
public class RadioEffectsTests
{
    private static readonly int BufferLength = Constants.OUTPUT_SAMPLE_RATE * 40 / 1000;

    // the noise is random, so it is turned down to nothing
    private static readonly ProfileSettings Quiet = new() { NoiseGainDb = -200, HfNoiseGainDb = -200 };

    public static IEnumerable<object[]> TransmittedCases()
    {
        yield return Case("am", Quiet, Modulation.AM);
        yield return Case("am_half_effect", Quiet with { RadioEffectsRatio = 0.5f }, Modulation.AM);
        yield return Case("am_no_effect", Quiet with { RadioEffectsRatio = 0 }, Modulation.AM);
        yield return Case("am_clipping", Quiet with { RadioEffectsClipping = true }, Modulation.AM);
        // the encryption is so sensitive that even inaudible noise changes the result
        yield return Case("am_encrypted", Quiet with { RadioBackgroundNoise = false }, Modulation.AM, 5);
        yield return Case("am_encrypted_no_effect", Quiet with { RadioEncryptionEffects = false }, Modulation.AM, 5);
        yield return Case("am_no_background", Quiet with { RadioBackgroundNoise = false }, Modulation.AM);
        yield return Case("fm_nato_tone", Quiet, Modulation.FM);
        yield return Case("fm_no_nato_tone", Quiet with { NatoTone = false }, Modulation.FM);
        yield return Case("havequick_tone", Quiet, Modulation.HAVEQUICK);
        yield return Case("havequick_louder_tone", Quiet with { HaveQuickToneVolume = 1 }, Modulation.HAVEQUICK);
        yield return Case("intercom", Quiet, Modulation.INTERCOM);
    }

    private static object[] Case(string name, ProfileSettings settings, Modulation modulation, int encryption = 0)
    {
        return new object[] { name, settings, modulation, encryption };
    }

    [TestMethod]
    [DynamicData(nameof(TransmittedCases))]
    public void Transmitted(string name, ProfileSettings settings, Modulation modulation, int encryption)
    {
        var pipeline = new ClientTransmissionPipelineProvider(new MemorySettings<ProfileSettings>(settings));
        var output = new StringBuilder();
        for (var i = 0; i < 3; i++)
        {
            var audio = Voice(i);
            pipeline.Process(Transmission(modulation, (short)encryption), audio);
            Describe(audio, output);
        }

        Golden.AssertText($"tx_{name}.txt", output.ToString());
    }

    [TestMethod]
    [DataRow("full", 1f, false)]
    [DataRow("half", 0.5f, false)]
    [DataRow("none", 0f, false)]
    [DataRow("clipping", 1f, true)]
    public void Received(string name, float ratio, bool clipping)
    {
        var settings = Quiet with { RadioEffectsRatio = ratio, RadioEffectsClipping = clipping };
        var pipeline = new ClientEffectsPipeline(new MemorySettings<ProfileSettings>(settings));
        var output = new StringBuilder();
        for (var i = 0; i < 3; i++)
        {
            var transmission = Transmission(Modulation.AM);
            transmission.PCMMonoAudio = Voice(i);
            transmission.PCMAudioLength = BufferLength;
            var audio = new float[BufferLength];
            // two people talking at once
            pipeline.ProcessSegments(audio,
                new[] { new TransmissionSegment(transmission), new TransmissionSegment(transmission) });
            Describe(audio, output);
        }

        Golden.AssertText($"rx_{name}.txt", output.ToString());
    }

    [TestMethod]
    public void AChangedSettingAppliesToTheNextBuffer()
    {
        var settings = new MemorySettings<ProfileSettings>(Quiet);
        var pipeline = new ClientTransmissionPipelineProvider(settings);
        pipeline.Process(Transmission(Modulation.AM), Voice(0));

        settings.Update(s => s with { RadioEffectsRatio = 0 });
        var audio = Voice(1);
        pipeline.Process(Transmission(Modulation.AM), audio);
        CollectionAssert.AreEqual(Voice(1), audio);
    }

    private static DeJitteredTransmission Transmission(Modulation modulation, short encryption = 0)
    {
        return new DeJitteredTransmission
            { Modulation = modulation, Encryption = encryption, Frequency = 251e6, Volume = 1, Decryptable = true };
    }

    private static float[] Voice(int buffer)
    {
        return Enumerable.Range(buffer * BufferLength, BufferLength)
            .Select(i => (double)i / Constants.OUTPUT_SAMPLE_RATE)
            .Select(t => (float)(0.08 * Math.Sin(2 * Math.PI * 310 * t) + 0.06 * Math.Sin(2 * Math.PI * 1700 * t)))
            .ToArray();
    }

    private static void Describe(float[] audio, StringBuilder output)
    {
        var rms = Math.Sqrt(audio.Average(s => (double)s * s));
        output.Append($"rms {Text(rms)} peak {Text(audio.Max(Math.Abs))}:");
        for (var i = 0; i < audio.Length; i += 97) output.Append(' ').Append(Text(audio[i]));
        output.Append('\n');
    }

    private static string Text(double value)
    {
        return (Math.Round(value, 3) + 0.0).ToString("0.000", CultureInfo.InvariantCulture);
    }
}