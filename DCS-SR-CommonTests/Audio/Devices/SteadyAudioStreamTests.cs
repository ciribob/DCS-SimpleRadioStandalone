using System;
using System.Linq;
using System.Threading;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Support;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Devices;

[TestClass]
public class SteadyAudioStreamTests
{
    private readonly FakeAudioBackend _backend = new();

    [TestMethod]
    public void TheDefaultTakesOverUntilTheChosenOneIsBack()
    {
        var failures = 0;
        using var stream = Open("headset");
        stream.Failed += _ => failures++;
        stream.Start();

        Unplug("headset");
        ShouldUse("default");
        Assert.AreEqual(1, failures);

        _backend.Unplugged.Remove("headset");
        ShouldUse("headset");
        Assert.AreEqual(1, failures, "the change back is not a failure");
        AssertNothingChanges();
    }

    [TestMethod]
    public void WithoutAnyDeviceItWaitsForTheFirst()
    {
        using var stream = Open("headset");
        stream.Start();
        _backend.Unplugged.Add("default");
        Unplug("headset");
        TestServer.WaitFor(() => _backend.Streams.TrueForAll(s => s.Closed), "silence");
        Thread.Sleep(100);
        Assert.AreEqual(1, _backend.Streams.Count);

        _backend.Unplugged.Remove("default");
        ShouldUse("default");
        _backend.Unplugged.Remove("headset");
        ShouldUse("headset");
    }

    [TestMethod]
    public void AnotherDefaultReplacesTheDefault()
    {
        using var stream = Open(null);
        stream.Start();
        _backend.Streams[0].Fail();
        TestServer.WaitFor(() => _backend.Streams.Count == 2 && _backend.Streams[1].Started, "the next default");
        AssertNothingChanges();
    }

    [TestMethod]
    public void TheDefaultDoesNotTakeOverWhereItMustNot()
    {
        using var stream = Open("recorder", false);
        stream.Start();
        Unplug("recorder");
        Thread.Sleep(150);
        Assert.AreEqual(1, _backend.Streams.Count);

        _backend.Unplugged.Remove("recorder");
        ShouldUse("recorder");
    }

    [TestMethod]
    public void ADeviceThatFailsAllTheTimeIsNotOpenedAllTheTime()
    {
        using var stream = Open(null);
        stream.Start();
        var until = Environment.TickCount64 + 500;
        while (Environment.TickCount64 < until)
        {
            var last = _backend.Streams.Last();
            if (last.Started && !last.Closed) last.Fail();
            Thread.Sleep(1);
        }

        Assert.IsTrue(_backend.Streams.Count is > 3 and < 30, $"{_backend.Streams.Count} times in half a second");
    }

    [TestMethod]
    public void AfterClosingNothingIsOpened()
    {
        var stream = Open("headset");
        stream.Start();
        Unplug("headset");
        stream.Dispose();
        var opened = _backend.Streams.Count;
        Thread.Sleep(150);
        Assert.AreEqual(opened, _backend.Streams.Count);
        Assert.IsTrue(_backend.Streams.TrueForAll(s => s.Closed));
    }

    [TestMethod]
    public void TheFirstTimeAMissingDeviceIsAnError()
    {
        _backend.Unplugged.Add("headset");
        Assert.Throws<InvalidOperationException>(() => Open("headset"));
    }

    private SteadyAudioStream Open(string device, bool defaultMayTakeOver = true)
    {
        return new SteadyAudioStream(_backend, device, id => _backend.OpenInput(id, 16000, _ => { }),
            defaultMayTakeOver, TimeSpan.FromMilliseconds(30));
    }

    private void Unplug(string device)
    {
        _backend.Unplugged.Add(device);
        _backend.Streams.Last().Fail();
    }

    private void ShouldUse(string device)
    {
        TestServer.WaitFor(
            () => _backend.Opened.Last() == $"in {device} 16000" &&
                  _backend.Streams.Last() is { Started: true, Closed: false },
            device);
        Assert.AreEqual(1, _backend.Streams.Count(s => !s.Closed), "never two at once");
    }

    private void AssertNothingChanges()
    {
        var opened = _backend.Streams.Count;
        Thread.Sleep(150);
        Assert.AreEqual(opened, _backend.Streams.Count);
    }
}