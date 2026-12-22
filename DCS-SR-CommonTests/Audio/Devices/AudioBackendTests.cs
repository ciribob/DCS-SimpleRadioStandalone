using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NAudio.Wave;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Devices;

/// <summary>What every backend must do. Each has its own class below.</summary>
public abstract class AudioBackendTests
{
    protected const int MicrophoneRate = 16000;
    protected static readonly TimeSpan Buffer = TimeSpan.FromMilliseconds(40);

    protected IAudioBackend Backend { get; private set; }
    protected string Input { get; private set; }
    protected string Output { get; private set; }

    /// <summary>Null ids are the default devices.</summary>
    protected abstract (IAudioBackend Backend, string Input, string Output) Open();

    [TestInitialize]
    public void Start()
    {
        (Backend, Input, Output) = Open();
    }

    [TestMethod]
    [DataRow(48000, 2)]
    [DataRow(48000, 1)]
    [DataRow(44100, 2)]
    [DataRow(16000, 1)]
    public void SpeakersTakeSoundAtItsOwnSpeed(int rate, int channels)
    {
        var source = new Source(rate, channels);
        using (var speakers = Backend.OpenOutput(Output, source, Buffer))
        {
            Assert.AreEqual(0, source.Frames, "nothing before the start");
            speakers.Start();
            TestServer.WaitFor(() => source.Frames > 0, "the first sound");
            var before = source.Frames;
            Thread.Sleep(1000);
            var second = source.Frames - before;
            Assert.IsTrue(second > rate * 0.8 && second < rate * 1.25, $"{second} frames in a second");
        }

        var after = source.Frames;
        Thread.Sleep(100);
        Assert.AreEqual(after, source.Frames, "nothing after closing");
    }

    [TestMethod]
    public void AMicrophoneGivesSoundOnOneThread()
    {
        var samples = 0;
        var threads = new HashSet<int>();
        using (var microphone = Backend.OpenInput(Input, MicrophoneRate, sound =>
               {
                   Interlocked.Add(ref samples, sound.Length);
                   lock (threads)
                   {
                       threads.Add(Environment.CurrentManagedThreadId);
                   }
               }))
        {
            Assert.AreEqual(0, samples, "nothing before the start");
            microphone.Start();
            TestServer.WaitFor(() => Volatile.Read(ref samples) > 0, "the first sound");
            var before = Volatile.Read(ref samples);
            Thread.Sleep(1000);
            var second = Volatile.Read(ref samples) - before;
            Assert.IsTrue(second > MicrophoneRate * 0.8 && second < MicrophoneRate * 1.25, $"{second} in a second");
        }

        var after = samples;
        Thread.Sleep(100);
        Assert.AreEqual(after, samples, "nothing after closing");
        Assert.AreEqual(1, threads.Count);
    }

    [TestMethod]
    public void UnusedDevicesCanBeClosed()
    {
        Backend.OpenOutput(Output, new Source(48000, 2), Buffer).Dispose();
        Backend.OpenInput(Input, MicrophoneRate, _ => { }).Dispose();
    }

    [TestMethod]
    public void AProblemWhilePlayingIsReported()
    {
        Exception problem = null;
        using var speakers = Backend.OpenOutput(Output, new Source(48000, 2, 4800), Buffer);
        speakers.Failed += ex => problem = ex;
        speakers.Start();
        TestServer.WaitFor(() => problem != null, "the problem");
        Assert.AreEqual("no more sound", problem.Message);
    }

    [TestMethod]
    public void ClosingIsNotAProblem()
    {
        var problems = 0;
        var speakers = Backend.OpenOutput(Output, new Source(48000, 2), Buffer);
        var microphone = Backend.OpenInput(Input, MicrophoneRate, _ => { });
        speakers.Failed += _ => problems++;
        microphone.Failed += _ => problems++;
        speakers.Start();
        microphone.Start();
        Thread.Sleep(100);
        speakers.Dispose();
        microphone.Dispose();
        Thread.Sleep(100);
        Assert.AreEqual(0, problems);
    }

    /// <summary>A quiet tone.</summary>
    protected sealed class Source(int rate, int channels, long failAfter = long.MaxValue, double pitch = 1000)
        : ISampleProvider
    {
        private long _frames;
        public long Frames => Interlocked.Read(ref _frames);
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(rate, channels);

        public int Read(float[] buffer, int offset, int count)
        {
            if (Frames > failAfter) throw new InvalidOperationException("no more sound");
            for (var i = 0; i < count / channels; i++, _frames++)
            for (var channel = 0; channel < channels; channel++)
                buffer[offset + i * channels + channel] = (float)(0.1 * Math.Sin(_frames * 2 * Math.PI * pitch / rate));
            return count;
        }
    }
}

[TestClass]
public class NullAudioBackendTests : AudioBackendTests
{
    protected override (IAudioBackend Backend, string Input, string Output) Open()
    {
        return (new NullAudioBackend(), null, null);
    }
}

/// <summary>
///     Only on computers with VB-Audio Virtual Cable (vb-audio.com/Cable), so that nobody hears the tests and they don't
///     listen to anybody.
/// </summary>
public abstract class CableBackendTests : AudioBackendTests
{
    protected abstract IAudioBackend Create();

    protected override (IAudioBackend Backend, string Input, string Output) Open()
    {
        if (!OperatingSystem.IsWindows()) Assert.Inconclusive("Windows only");
        var backend = Create();
        var input = backend.Inputs().FirstOrDefault(device => device.Name.StartsWith("CABLE Output"));
        var output = backend.Outputs().FirstOrDefault(device => device.Name.StartsWith("CABLE Input"));
        if (input == null || output == null) Assert.Inconclusive("Needs a virtual cable");
        return (backend, input.Id, output.Id);
    }

    [TestMethod]
    [DataRow(48000, 2)]
    [DataRow(16000, 1)]
    public void WhatIsPlayedIsRecorded(int rate, int channels)
    {
        var heard = new List<short>();
        using (var microphone = Backend.OpenInput(Input, MicrophoneRate, sound => heard.AddRange(sound.ToArray())))
        using (var speakers = Backend.OpenOutput(Output, new Source(rate, channels, pitch: 440), Buffer))
        {
            speakers.Start();
            microphone.Start();
            Thread.Sleep(1500);
        }

        // the second half, when everything has settled
        var sound = heard.Skip(heard.Count / 2).ToArray();
        var pitch = sound.Zip(sound.Skip(1), (a, b) => a < 0 && b >= 0).Count(up => up) /
                    (sound.Length / (double)MicrophoneRate);
        Assert.AreEqual(440, pitch, 5);
        Assert.IsTrue(sound.Max() > 1000, $"level {sound.Max()}");
    }

    [TestMethod]
    public void AnUnknownDeviceIsAnError()
    {
        Assert.Throws<Exception>(() => Backend.OpenOutput("nonsense", new Source(48000, 2), Buffer));
        Assert.Throws<Exception>(() => Backend.OpenInput("nonsense", MicrophoneRate, _ => { }));
    }
}

[TestClass]
[DoNotParallelize]
[TestCategory("Devices")]
public class WasapiBackendTests : CableBackendTests
{
    protected override IAudioBackend Create()
    {
        return new WasapiBackend();
    }
}

[TestClass]
[DoNotParallelize]
[TestCategory("Devices")]
public class MiniAudioBackendTests : CableBackendTests
{
    protected override IAudioBackend Create()
    {
        return new MiniAudioBackend();
    }

    [TestMethod]
    public void DevicesHaveTheSameIdsAsInTheOtherWindowsBackend()
    {
        var windows = new WasapiBackend();
        CollectionAssert.AreEquivalent(windows.Inputs().ToList(), Backend.Inputs().ToList());
        CollectionAssert.AreEquivalent(windows.Outputs().ToList(), Backend.Outputs().ToList());
    }
}