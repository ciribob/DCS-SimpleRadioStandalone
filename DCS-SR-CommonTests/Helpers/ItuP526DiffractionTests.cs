using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Helpers;

[TestClass]
public class ItuP526DiffractionTests
{
    private const double MHz = 1e6;

    [TestMethod]
    public void Below10MHz_NoDiffractionLoss()
    {
        var loss = ItuP526Diffraction.DiffractionLossDb(100_000, 9.999 * MHz, 100, 100);

        Assert.AreEqual(0, loss);
    }

    [TestMethod]
    public void ClearPath_NoDiffractionLoss()
    {
        var loss = ItuP526Diffraction.DiffractionLossDb(1_000, 121.5 * MHz, 100, 100);

        Assert.AreEqual(0, loss);
    }

    [TestMethod]
    public void InterpolatedLoss_MatchesReference()
    {
        var loss = ItuP526Diffraction.DiffractionLossDb(50_000, 121.5 * MHz, 100, 100);

        Assert.AreEqual(6.029846767384003, loss, 1e-6);
    }

    [TestMethod]
    public void OverHorizonLoss_MatchesReference()
    {
        var loss = ItuP526Diffraction.DiffractionLossDb(100_000, 121.5 * MHz, 100, 100);

        Assert.AreEqual(26.02786264498635, loss, 1e-6);
    }

    [TestMethod]
    public void Below20MHz_UsesSurfaceAdmittanceBeta()
    {
        var loss = ItuP526Diffraction.DiffractionLossDb(100_000, 10 * MHz, 100, 100);

        Assert.AreEqual(34.26867456232985, loss, 1e-6);
    }

    [TestMethod]
    public void DiffractionLoss_IsSymmetric()
    {
        var first = ItuP526Diffraction.DiffractionLossDb(60_000, 121.5 * MHz, 50, 200);
        var second = ItuP526Diffraction.DiffractionLossDb(60_000, 121.5 * MHz, 200, 50);

        Assert.AreEqual(first, second, 1e-6);
        Assert.IsTrue(first > 0);
    }

    [TestMethod]
    public void BeyondHorizonLoss_IncreasesWithDistance()
    {
        var near = ItuP526Diffraction.DiffractionLossDb(80_000, 121.5 * MHz, 100, 100);
        var mid = ItuP526Diffraction.DiffractionLossDb(100_000, 121.5 * MHz, 100, 100);
        var far = ItuP526Diffraction.DiffractionLossDb(130_000, 121.5 * MHz, 100, 100);

        Assert.IsTrue(near > 0);
        Assert.IsTrue(mid > near);
        Assert.IsTrue(far > mid);
    }

    [TestMethod]
    public void MinimumAntennaHeight_IsApplied()
    {
        var zeroHeights = ItuP526Diffraction.DiffractionLossDb(1_000, 121.5 * MHz, 0, 0);
        var minimumHeights = ItuP526Diffraction.DiffractionLossDb(
            1_000, 121.5 * MHz, ItuP526Diffraction.MinimumAntennaHeightMeters,
            ItuP526Diffraction.MinimumAntennaHeightMeters);

        Assert.AreEqual(minimumHeights, zeroHeights, 1e-9);
        Assert.IsTrue(zeroHeights > 0);
    }

    [TestMethod]
    public void InvalidInputs_NoDiffractionLoss()
    {
        Assert.AreEqual(0, ItuP526Diffraction.DiffractionLossDb(0, 121.5 * MHz, 100, 100));
        Assert.AreEqual(0, ItuP526Diffraction.DiffractionLossDb(-1_000, 121.5 * MHz, 100, 100));
        Assert.AreEqual(0, ItuP526Diffraction.DiffractionLossDb(double.NaN, 121.5 * MHz, 100, 100));
        Assert.AreEqual(0, ItuP526Diffraction.DiffractionLossDb(1_000, 0, 100, 100));
        Assert.AreEqual(0, ItuP526Diffraction.DiffractionLossDb(1_000, 121.5 * MHz, double.NaN, 100));
    }
}
