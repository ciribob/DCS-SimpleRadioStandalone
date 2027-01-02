using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Audio.RadioModels;
using SRS.Audio.Receiving;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Tests.Support;

namespace SRS.Audio.Tests;

[TestClass]
public class AmbientProviderTests
{
    private static readonly int FrameSamples = Constants.OUTPUT_SAMPLE_RATE / 25;
    private const float AmbientAmplitude = 0.1f;

    [TestMethod]
    public async Task Render_OpenMicWithoutSpeech_UsesFallbackAmbient()
    {
        var setup = new AmbientProviderSetup();
        await setup.Station.MeasureAmbientAsync(setup.Context.Sounds.Effects);

        var buffer = new float[FrameSamples];
        setup.Provider.Render(setup.Station, setup.Ambient, 0f, buffer);
        var firstRms = CalculateRms(buffer);

        setup.Provider.Render(setup.Station, setup.Ambient, 0f, buffer);
        var steadyRms = CalculateRms(buffer);

        Assert.IsTrue(steadyRms > 1e-4f, $"Ambient was silent during open mic: {steadyRms}");
        Assert.AreEqual(firstRms, steadyRms, steadyRms * 0.1f);
    }

    [TestMethod]
    public async Task Render_FirstMeasuredVoice_DucksSmoothlyToMeasuredReference()
    {
        var setup = new AmbientProviderSetup();
        await setup.Station.MeasureAmbientAsync(setup.Context.Sounds.Effects);
        var buffer = new float[FrameSamples];

        // Open mic before speech: the fallback reference supplies the ambient level.
        setup.Provider.Render(setup.Station, setup.Ambient, 0f, buffer);
        setup.Provider.Render(setup.Station, setup.Ambient, 0f, buffer);
        var fallbackRms = CalculateRms(buffer);

        var measuredReference = (float)Decibels.DecibelsToLinear(-40d);
        var frameRms = new float[20];
        for (var i = 0; i < frameRms.Length; i++)
        {
            setup.Provider.Render(setup.Station, setup.Ambient, measuredReference, buffer);
            frameRms[i] = CalculateRms(buffer);
        }

        // The ~100 ms settle window keeps the fallback reference for the first frames.
        var targetRms = fallbackRms * measuredReference / AmbientProvider.DefaultVoiceReferenceRms;
        Assert.AreEqual(fallbackRms, frameRms[0], fallbackRms * 0.02f);
        Assert.AreEqual(fallbackRms, frameRms[1], fallbackRms * 0.02f);

        // Once settled, ducking starts smoothly, but does not jump to the target.
        Assert.IsTrue(frameRms[2] < fallbackRms * 0.9f,
            $"Ambient did not start ducking: first={frameRms[2]}, fallback={fallbackRms}");
        Assert.IsTrue(frameRms[2] > targetRms * 1.5f,
            $"Ambient jumped straight to target: first={frameRms[2]}, target={targetRms}");

        for (var i = 1; i < frameRms.Length; i++)
        {
            Assert.IsTrue(frameRms[i] <= frameRms[i - 1] + 1e-6f,
                $"Ambient duck was not monotonic at frame {i}: {frameRms[i - 1]} -> {frameRms[i]}");
        }

        // The ~100 ms duck reaches the measured reference well within the old half second.
        Assert.AreEqual(targetRms, frameRms[8], targetRms * 0.1f,
            $"Ambient had not settled after the duck: got={frameRms[8]}, target={targetRms}");
        Assert.AreEqual(targetRms, frameRms[^1], targetRms * 0.02f,
            $"Ambient final level did not match measured reference: got={frameRms[^1]}, target={targetRms}");
    }

    [TestMethod]
    public async Task Render_RisingFirstMeasurement_UsesSettledMaximumWithoutDip()
    {
        var setup = new AmbientProviderSetup();
        await setup.Station.MeasureAmbientAsync(setup.Context.Sounds.Effects);
        var buffer = new float[FrameSamples];

        setup.Provider.Render(setup.Station, setup.Ambient, 0f, buffer);
        setup.Provider.Render(setup.Station, setup.Ambient, 0f, buffer);
        var fallbackRms = CalculateRms(buffer);

        var lowFirstFrame = 0.005f;
        var settledReference = 0.04f;
        var targetRms = fallbackRms * settledReference / AmbientProvider.DefaultVoiceReferenceRms;
        var frameRms = new float[20];
        for (var i = 0; i < frameRms.Length; i++)
        {
            setup.Provider.Render(setup.Station, setup.Ambient, i == 0 ? lowFirstFrame : settledReference, buffer);
            frameRms[i] = CalculateRms(buffer);
        }

        Assert.AreEqual(fallbackRms, frameRms[0], fallbackRms * 0.02f);
        Assert.AreEqual(fallbackRms, frameRms[1], fallbackRms * 0.02f);
        for (var i = 2; i < frameRms.Length; i++)
        {
            Assert.IsTrue(frameRms[i] >= targetRms * 0.95f,
                $"Ambient dipped below the settled target at frame {i}: got={frameRms[i]}, target={targetRms}");
        }

        Assert.AreEqual(targetRms, frameRms[^1], targetRms * 0.02f,
            $"Ambient final level did not match the settled reference: got={frameRms[^1]}, target={targetRms}");
    }

    [TestMethod]
    public async Task Render_SwitchingStationTrack_LoadsNewLoopAndUsesItsRms()
    {
        var nameA = "ambtesta" + Guid.NewGuid().ToString("N");
        var nameB = "ambtestb" + Guid.NewGuid().ToString("N");
        var context = new TestAudioContext { Sounds = new RadioSounds(fileName => new MemoryStream(BuildConstantWav(
                fileName.StartsWith(nameA, StringComparison.Ordinal) ? 0.1f : 0.05f, Constants.OUTPUT_SAMPLE_RATE))) };
        var provider = new AmbientProvider(context, 0d);
            var stationA = new StationModel(nameA, null, null, -16.5f);
            var stationB = new StationModel(nameB, null, null, -16.5f);
            var ambientA = new Ambient { abType = nameA, GainOffsetDB = 0f };
            var ambientB = new Ambient { abType = nameB, GainOffsetDB = 0f };
            await stationA.MeasureAmbientAsync(context.Sounds.Effects);
            await stationB.MeasureAmbientAsync(context.Sounds.Effects);

            var buffer = new float[FrameSamples];
            var voiceReference = AmbientProvider.DefaultVoiceReferenceRms;
            provider.Render(stationA, ambientA, voiceReference, buffer);
            provider.Render(stationA, ambientA, voiceReference, buffer);

            provider.Render(stationB, ambientB, voiceReference, buffer);
            provider.Render(stationB, ambientB, voiceReference, buffer);
            var rmsB = CalculateRms(buffer);

            var expectedRms = voiceReference * (float)Decibels.DecibelsToLinear(-16.5d);
            Assert.AreEqual(expectedRms, rmsB, expectedRms * 0.05f,
                $"Ambient after switching station did not use the new loop: got={rmsB}, expected={expectedRms}");
    }

    [TestMethod]
    public async Task PrepareAsync_ReturnsSharedTaskAndCachesRms()
    {
        var setup = new AmbientProviderSetup();

        var first = setup.Station.MeasureAmbientAsync(setup.Context.Sounds.Effects);
        var second = setup.Station.MeasureAmbientAsync(setup.Context.Sounds.Effects);

        Assert.AreSame(first, second);
        var rms = await first;
        Assert.AreEqual(AmbientAmplitude, rms, 0.001f);
    }

    [TestMethod]
    public async Task Render_WhilePreparationPending_DoesNotBlockAndStaysSilent()
    {
        var setup = new AmbientProviderSetup(loaderDelayMs: 200);
        var prepareTask = setup.Station.MeasureAmbientAsync(setup.Context.Sounds.Effects);
        var buffer = new float[FrameSamples];

        var started = Stopwatch.GetTimestamp();
        setup.Provider.Render(setup.Station, setup.Ambient, 0f, buffer);
        var elapsed = Stopwatch.GetElapsedTime(started);

        Assert.IsFalse(prepareTask.IsCompleted);
        Assert.IsTrue(elapsed < TimeSpan.FromMilliseconds(100),
            $"Render blocked on ambient preparation: {elapsed}");
        Assert.AreEqual(0f, CalculateRms(buffer), 1e-9f);

        await prepareTask;
        setup.Provider.Render(setup.Station, setup.Ambient, 0f, buffer);
        Assert.IsTrue(CalculateRms(buffer) > 1e-4f,
            $"Ambient did not render after preparation completed: {CalculateRms(buffer)}");
    }

    [TestMethod]
    [DataRow(0f, 0f, 1f)]
    [DataRow(6f, 0f, 1.995f)]
    [DataRow(0f, -20f, 0.1f, DisplayName = "quieter in the settings")]
    [DataRow(0f, -500f, 0.001f, DisplayName = "a setting edited by hand")]
    [DataRow(40f, 20f, 6.683f, DisplayName = "never louder than the voice")]
    [DataRow(null, 0f, 0f)]
    public async Task SenderAndListenerAddToTheUsualLevel(float? offset, float setting, float expected)
    {
        var setup = new AmbientProviderSetup();
        setup.Context.Effects = new RadioEffectOptions { AmbientCockpitNoiseGainDb = setting };
        await setup.Station.MeasureAmbientAsync(setup.Context.Sounds.Effects);

        var ambient = new Ambient { abType = setup.Ambient.abType, GainOffsetDB = offset };
        var buffer = new float[FrameSamples];
        for (var i = 0; i < 5; i++) setup.Provider.Render(setup.Station, ambient, 0f, buffer);

        var usual = AmbientProvider.DefaultVoiceReferenceRms * (float)Decibels.DecibelsToLinear(-16.5d);
        Assert.AreEqual(usual * expected, CalculateRms(buffer), usual * expected * 0.02f + 1e-7f);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("no such cockpit")]
    public async Task SomeHaveNone(string type)
    {
        var context = new TestAudioContext();
        var station = new StationModelFactory([]).Get(type);
        await station.MeasureAmbientAsync(context.Sounds.Effects);
        var provider = new AmbientProvider(context, 0.5);
        var buffer = new float[FrameSamples];
        for (var i = 0; i < 3; i++) provider.Render(station, new Ambient { abType = type, GainOffsetDB = 0 }, 0.1f, buffer);
        Assert.AreEqual(0f, CalculateRms(buffer));
    }

    private sealed class AmbientProviderSetup
    {
        public AmbientProviderSetup(int loaderDelayMs = 0)
        {
            var ambientName = "ambtest" + Guid.NewGuid().ToString("N");
            Context = new TestAudioContext
            {
                Sounds = new RadioSounds(name =>
                {
                    if (name.StartsWith(ambientName)) Thread.Sleep(loaderDelayMs);
                    return new MemoryStream(BuildConstantWav(AmbientAmplitude, Constants.OUTPUT_SAMPLE_RATE));
                })
            };
            Station = new StationModel(ambientName, null, null, -16.5f);
            Ambient = new Ambient { abType = ambientName, GainOffsetDB = 0f };
            Provider = new AmbientProvider(Context, 0d);
            _ = Context.Sounds.Effects;
        }

        public TestAudioContext Context { get; }
        public StationModel Station { get; }
        public Ambient Ambient { get; }
        public AmbientProvider Provider { get; }
    }

    private static float CalculateRms(float[] samples)
    {
        var sum = 0d;
        foreach (var sample in samples)
            sum += (double)sample * sample;
        return (float)Math.Sqrt(sum / samples.Length);
    }

    private static byte[] BuildConstantWav(float amplitude, int sampleCount)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        var sample = (short)Math.Round(amplitude * short.MaxValue);
        var dataSize = sampleCount * sizeof(short);

        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataSize);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(Constants.OUTPUT_SAMPLE_RATE);
        writer.Write(Constants.OUTPUT_SAMPLE_RATE * sizeof(short));
        writer.Write((short)sizeof(short));
        writer.Write((short)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataSize);
        for (var i = 0; i < sampleCount; i++)
            writer.Write(sample);

        writer.Flush();
        return stream.ToArray();
    }
}
