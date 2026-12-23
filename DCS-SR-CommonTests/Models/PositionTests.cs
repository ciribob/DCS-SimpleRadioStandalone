using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Client.Net;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Models;

[TestClass]
public class PositionTests
{
    [TestMethod]
    [DataRow(0.0, 0.0, false)]
    [DataRow(0.0, 41.6, true)] // on the equator
    [DataRow(49.3, 0.0, true)] // on the Greenwich meridian, which crosses the Normandy map
    [DataRow(41.6, 41.6, true)]
    public void OnlyZeroZeroMeansNoPosition(double lat, double lng, bool valid) // was known bug #6
    {
        var position = new LatLngPosition { lat = lat, lng = lng };
        Assert.AreEqual(valid, position.IsValid());

        var client = new RemoteClient { LatLngPosition = position, LineOfSightLoss = 0.8f };
        Assert.AreEqual(valid ? 0.8f : 0f, client.LineOfSightLoss);
    }

    [TestMethod]
    public void MonotonicClockLooksLikeTheCurrentTimeAndOnlyMovesForward()
    {
        var first = MonotonicClock.Ticks;
        Assert.AreEqual(System.DateTime.UtcNow.Ticks, first, System.TimeSpan.TicksPerMinute);
        System.Threading.Thread.Sleep(20);
        Assert.IsTrue(MonotonicClock.Ticks - first >= System.TimeSpan.FromMilliseconds(15).Ticks);
    }
}
