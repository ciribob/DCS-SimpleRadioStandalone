using Ciribob.DCS.SimpleRadio.Standalone.Common.Itu;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Itu;

[TestClass]
public class P526DiffractionTests
{
    private const double MHz = 1e6;

    [TestMethod]
    public void Below10MHz_NoDiffractionLoss()
    {
        var loss = P526Diffraction.DiffractionLossDb(100_000, 9.999 * MHz, 100, 100);

        Assert.AreEqual(0, loss);
    }

    [TestMethod]
    public void ClearPath_NoDiffractionLoss()
    {
        var loss = P526Diffraction.DiffractionLossDb(1_000, 121.5 * MHz, 100, 100);

        Assert.AreEqual(0, loss);
    }

    [TestMethod]
    public void InterpolatedLoss_MatchesReference()
    {
        var loss = P526Diffraction.DiffractionLossDb(50_000, 121.5 * MHz, 100, 100);

        Assert.AreEqual(6.029846767384003, loss, 1e-6);
    }

    [TestMethod]
    public void OverHorizonLoss_MatchesReference()
    {
        var loss = P526Diffraction.DiffractionLossDb(100_000, 121.5 * MHz, 100, 100);

        Assert.AreEqual(26.02786264498635, loss, 1e-6);
    }

    [TestMethod]
    public void Below20MHz_UsesSurfaceAdmittanceBeta()
    {
        var loss = P526Diffraction.DiffractionLossDb(100_000, 10 * MHz, 100, 100);

        Assert.AreEqual(34.26867456232985, loss, 1e-6);
    }

    [TestMethod]
    public void DiffractionLoss_IsSymmetric()
    {
        var first = P526Diffraction.DiffractionLossDb(60_000, 121.5 * MHz, 50, 200);
        var second = P526Diffraction.DiffractionLossDb(60_000, 121.5 * MHz, 200, 50);

        Assert.AreEqual(first, second, 1e-6);
        Assert.IsTrue(first > 0);
    }

    [TestMethod]
    public void BeyondHorizonLoss_IncreasesWithDistance()
    {
        var near = P526Diffraction.DiffractionLossDb(80_000, 121.5 * MHz, 100, 100);
        var mid = P526Diffraction.DiffractionLossDb(100_000, 121.5 * MHz, 100, 100);
        var far = P526Diffraction.DiffractionLossDb(130_000, 121.5 * MHz, 100, 100);

        Assert.IsTrue(near > 0);
        Assert.IsTrue(mid > near);
        Assert.IsTrue(far > mid);
    }

    [TestMethod]
    public void MinimumAntennaHeight_IsApplied()
    {
        var zeroHeights = P526Diffraction.DiffractionLossDb(1_000, 121.5 * MHz, 0, 0);
        var minimumHeights = P526Diffraction.DiffractionLossDb(
            1_000, 121.5 * MHz, P526Diffraction.MinimumAntennaHeightMeters,
            P526Diffraction.MinimumAntennaHeightMeters);

        Assert.AreEqual(minimumHeights, zeroHeights, 1e-9);
        Assert.IsTrue(zeroHeights > 0);
    }

    [TestMethod]
    public void InvalidInputs_NoDiffractionLoss()
    {
        Assert.AreEqual(0, P526Diffraction.DiffractionLossDb(0, 121.5 * MHz, 100, 100));
        Assert.AreEqual(0, P526Diffraction.DiffractionLossDb(-1_000, 121.5 * MHz, 100, 100));
        Assert.AreEqual(0, P526Diffraction.DiffractionLossDb(double.NaN, 121.5 * MHz, 100, 100));
        Assert.AreEqual(0, P526Diffraction.DiffractionLossDb(1_000, 0, 100, 100));
        Assert.AreEqual(0, P526Diffraction.DiffractionLossDb(1_000, 121.5 * MHz, double.NaN, 100));
    }
}
