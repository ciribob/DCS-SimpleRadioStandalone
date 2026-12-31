using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Itu;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Helpers;

[TestClass]
public class RadioCalculatorTests
{
    [TestMethod]
    public void GroundDistanceHaversine_UsesSharedEarthRadius()
    {
        var first = new LatLngPosition { lat = 0, lng = 0, alt = 0 };
        var second = new LatLngPosition { lat = 1, lng = 0, alt = 0 };

        var expected = P526Diffraction.EarthRadiusKm * 1e3 * Math.PI / 180;
        var actual = RadioCalculator.CalculateGroundDistanceHaversine(first, second);

        Assert.AreEqual(expected, actual, 1e-3);
    }
}
