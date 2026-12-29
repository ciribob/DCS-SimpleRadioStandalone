using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Audio.Mixing;
using SRS.Audio.Noise;
using SRS.Audio.Receiving;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Tests.Support;

namespace SRS.Audio.Tests;

/// <summary>What the radio effects do to a voice, with the built-in radio models.</summary>
[TestClass]
public class RadioEffectsTests
{
    private static readonly int BufferLength = Constants.OUTPUT_SAMPLE_RATE * 40 / 1000;

    private static readonly RadioEffectOptions Quiet = new();

    public static IEnumerable<object[]> TransmittedCases()
    {
        yield return Case("am", Quiet, Modulation.AM);
        yield return Case("am_half_effect", Quiet with { EffectsRatio = 0.5f }, Modulation.AM);
        yield return Case("am_no_effect", Quiet with { EffectsRatio = 0 }, Modulation.AM);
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

    private static object[] Case(string name, RadioEffectOptions settings, Modulation modulation, int encryption = 0)
    {
        return new object[] { name, settings, modulation, encryption };
    }

    [TestMethod]
    [DynamicData(nameof(TransmittedCases))]
    public void Transmitted(string name, object settings, Modulation modulation, int encryption)
    {
        var pipeline = new ClientTransmissionPipelineProvider(new TestAudioContext((RadioEffectOptions)settings));
        var output = new StringBuilder();
        for (var i = 0; i < 3; i++)
        {
            using var frame = Transmission(Voice(i), modulation, (short)encryption);
            pipeline.Process(frame);
            Describe(frame.Audio.Span.ToArray(), output);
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
        var settings = Quiet with { EffectsRatio = ratio, RadioEffectsClipping = clipping };
        var pipeline = new ClientEffectsPipeline(new TestAudioContext(settings));
        var output = new StringBuilder();
        for (var i = 0; i < 3; i++)
        {
            var audio = new float[BufferLength];
            // two people talking at once
            using var first = Transmission(Voice(i));
            using var second = Transmission(Voice(i));
            pipeline.ProcessSegments(audio, [first, second], [], []);
            Describe(audio, output);
        }

        Golden.AssertText($"rx_{name}.txt", output.ToString());
    }

    [TestMethod]
    [DataRow(-60, -80)]
    [DataRow(-80, -60)]
    public void TheNearerOfTwoFMCallersIsHeard(double firstPower, double secondPower) // was known bug #158
    {
        var context = new TestAudioContext(Quiet with { EffectsRatio = 0 });
        context.Effects = context.Effects with { RealisticRadioRxInterference = true };
        var audio = new float[BufferLength];
        new ClientEffectsPipeline(context).ProcessSegments(audio,
            [Caller(firstPower, 0.1f), Caller(secondPower, 0.3f)], [], []);
        Assert.AreEqual(firstPower > secondPower ? 0.1f : 0.3f, audio[100], 0.001f);

        TransmissionFrame Caller(double power, float level)
        {
            return Transmission(Enumerable.Repeat(level, BufferLength).ToArray(), Modulation.FM, power: power);
        }
    }

    [TestMethod]
    public void TwoAMCallersDisturbEachOther()
    {
        var context = new TestAudioContext(Quiet with { EffectsRatio = 0, RealisticRadioRxInterference = true });
        var pipeline = new ClientEffectsPipeline(context);
        var alone = Loudness(1);
        // their frequencies are never exactly the same, which is a whistle. A far weaker one makes none
        Assert.IsGreaterThan(alone * 1.8, Loudness(2, -60));
        Assert.IsLessThan(alone * 1.1, Loudness(2, -100));
        return;

        double Loudness(int callers, double second = 0)
        {
            var heard = new List<float>();
            for (var i = 0; i < 25; i++)
            {
                using var first = Transmission(Voice(i), sender: "Anna", power: -60);
                using var other = Transmission(Voice(i + 100), sender: "Bert", power: second);
                var audio = new float[BufferLength];
                pipeline.ProcessSegments(audio, callers == 1 ? [first] : [first, other], [], []);
                heard.AddRange(audio);
            }

            return Math.Sqrt(heard.Skip(BufferLength * 5).Average(sample => (double)sample * sample));
        }
    }

    [TestMethod]
    [DataRow(1, false, true, false)]
    [DataRow(1, true, true, false, DisplayName = "the player and somebody else")]
    [DataRow(2, false, true, false)]
    [DataRow(2, true, true, true, DisplayName = "the player and two others")]
    [DataRow(3, false, true, true)]
    [DataRow(3, true, false, false, DisplayName = "without interference on the server")]
    public void TwoCanTalkAtOnceOnHaveQuick(int callers, bool transmitting, bool interference, bool garbled) // #29
    {
        var context = new TestAudioContext(Quiet with { EffectsRatio = 0, RealisticRadioRxInterference = interference });
        var pipeline = new ClientEffectsPipeline(context);
        double difference = 0;
        for (var i = 0; i < 25; i++)
        {
            // two frames of one caller are still one caller
            var calls = Enumerable.Range(0, callers)
                .Select(caller => Transmission(Voice(i + 100 * caller), Modulation.HAVEQUICK, power: -60, sender: $"caller{caller}"))
                .Append(Transmission(new float[BufferLength], Modulation.HAVEQUICK, power: -60, sender: "caller0")).ToList();
            var clear = new float[BufferLength];
            foreach (var call in calls)
                for (var sample = 0; sample < BufferLength; sample++) clear[sample] += call.Audio.Span[sample];

            var heard = new float[BufferLength];
            pipeline.ProcessSegments(heard, calls, [], [], transmitting: transmitting);
            difference = Math.Max(difference, heard.Zip(clear, (a, b) => Math.Abs(a - b)).Max());
            calls.ForEach(call => call.Dispose());
        }

        if (garbled) Assert.IsGreaterThan(0.3, difference);
        else Assert.IsLessThan(0.0001, difference);
    }

    [TestMethod]
    public void AWeakSignalIsNoisier()
    {
        double Noise(double power, double frequency = 251e6)
        {
            var context = new TestAudioContext(Quiet with { EffectsRatio = 0 });
            var atmosphere = new ITU_P372_18_NoiseProvider { SampleRate = 48000 };
            var pipeline = new ClientEffectsPipeline(context);
            var noise = new float[BufferLength];
            var audio = new float[BufferLength];
            double sum = 0;
            const int buffers = 100; // it is random: 40 ms alone can be 20% louder than the next
            for (var i = 0; i < buffers; i++)
            {
                atmosphere.Advance(TimeSpan.FromMilliseconds(40));
                atmosphere.Read(noise, frequency);
                using var silence = Transmission(new float[BufferLength], power: power, frequency: frequency);
                pipeline.ProcessSegments(audio, [silence], noise, []);
                sum += audio.Average(sample => (double)sample * sample);
            }

            return Math.Sqrt(sum / buffers);
        }

        // 20 dB less signal is 20 dB more noise
        Assert.AreEqual(10, Noise(-80) / Noise(-60), 1);
        Assert.IsGreaterThan(5 * Noise(-80), Noise(-80, 10e6), "HF is noisy");
    }

    [TestMethod]
    [DataRow(false, true)]
    [DataRow(true, false, DisplayName = "no effects on a lobby frequency")]
    public void NoiseIsOnlyThereWhenItShouldBe(bool noAudioEffects, bool expected)
    {
        var noise = Enumerable.Repeat(1f, BufferLength).ToArray();
        using var call = Transmission(new float[BufferLength], power: -60, noAudioEffects: noAudioEffects);
        var output = new float[BufferLength];
        new ClientEffectsPipeline(new TestAudioContext(Quiet)).ProcessSegments(output, [call], noise, noise);
        Assert.AreEqual(expected, output.Any(sample => sample != 0));
    }

    [TestMethod]
    public void AnAMCallDoesNotStartWithAClick()
    {
        var pipeline = new ClientEffectsPipeline(new TestAudioContext(Quiet with { RealisticRadioRxInterference = true }));
        for (var i = 0; i < 10; i++)
        {
            // an FM call in between must not bring it back
            using var call = Transmission(new float[BufferLength], i == 5 ? Modulation.FM : Modulation.AM, power: -60);
            var output = new float[BufferLength];
            pipeline.ProcessSegments(output, [call], [], []);
            Assert.IsLessThan(0.01f, output.Max(Math.Abs), $"buffer {i}");
        }
    }

    [TestMethod]
    public void AChangedSettingAppliesToTheNextBuffer()
    {
        var context = new TestAudioContext(Quiet);
        var pipeline = new ClientTransmissionPipelineProvider(context);
        using (var first = Transmission(Voice(0))) pipeline.Process(first);

        context.Effects = context.Effects with { EffectsRatio = 0 };
        for (var i = 1; i < 25; i++) // a change fades in
        {
            using var frame = Transmission(Voice(i));
            pipeline.Process(frame);
            if (i < 24) continue;
            var clean = Level(Voice(i));
            Assert.AreEqual(clean.High / clean.Low, Level(frame.Audio.Span).High / Level(frame.Audio.Span).Low, 0.1);
        }

        return;

        // of both tones: the radio would change how much there is of each
        static (double Low, double High) Level(ReadOnlySpan<float> audio)
        {
            return (Part(audio, 310), Part(audio, 1700));
        }

        static double Part(ReadOnlySpan<float> audio, double pitch)
        {
            double sin = 0, cos = 0;
            for (var i = 0; i < audio.Length; i++)
            {
                sin += audio[i] * Math.Sin(2 * Math.PI * pitch * i / 48000);
                cos += audio[i] * Math.Cos(2 * Math.PI * pitch * i / 48000);
            }

            return Math.Sqrt(sin * sin + cos * cos);
        }
    }

    private static TransmissionFrame Transmission(float[] voice, Modulation modulation = Modulation.AM,
        short encryption = 0, double power = double.PositiveInfinity, string sender = "somebody", double frequency = 251e6,
        bool noAudioEffects = false)
    {
        var audio = new PooledArray<float>(voice.Length);
        voice.CopyTo(audio.Span);
        var id = ShortGuid.Decode(sender.PadRight(22, '-'));
        return new TransmissionFrame
        {
            Guid = id, OriginalClientGuid = id, Audio = audio,
            Receiver = new ClientAudioReceiver
            {
                Modulation = modulation, Encryption = encryption, Frequency = frequency, Volume = 1, Decryptable = true,
                ReceivedPowerDbm = power, NoAudioEffects = noAudioEffects
            }
        };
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