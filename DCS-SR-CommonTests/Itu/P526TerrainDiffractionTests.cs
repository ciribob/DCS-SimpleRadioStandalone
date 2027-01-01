using Ciribob.DCS.SimpleRadio.Standalone.Common.Itu;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Itu;

[TestClass]
public class P526TerrainDiffractionTests
{
    private const double MHz = 1e6;

    [TestMethod]
    public void InvalidInputs_NoLoss()
    {
        var path = new GroundPath(1, 20, 20, 0);

        Assert.AreEqual(0, P526TerrainDiffraction.LossDb(0, 121.5 * MHz, path));
        Assert.AreEqual(0, P526TerrainDiffraction.LossDb(-1, 121.5 * MHz, path));
        Assert.AreEqual(0, P526TerrainDiffraction.LossDb(double.NaN, 121.5 * MHz, path));
        Assert.AreEqual(0, P526TerrainDiffraction.LossDb(10_000, 0, path));
    }

    [TestMethod]
    public void BlockedPath_HasLoss()
    {
        var loss = P526TerrainDiffraction.LossDb(50_000, 121.5 * MHz, new GroundPath(1, 10, 10, 0));

        Assert.IsTrue(loss > 0);
    }

    [TestMethod]
    public void SwappingEnds_IsSymmetric()
    {
        var first = P526TerrainDiffraction.LossDb(50_000, 121.5 * MHz, new GroundPath(1, 20, 30, 0));
        var second = P526TerrainDiffraction.LossDb(50_000, 121.5 * MHz, new GroundPath(1, 30, 20, 0));

        Assert.AreEqual(first, second, 1e-9);
    }

    [TestMethod]
    public void TallerRidge_HasMoreLoss()
    {
        var low = P526TerrainDiffraction.LossDb(50_000, 121.5 * MHz, new GroundPath(0.2, 20, 20, 0));
        var high = P526TerrainDiffraction.LossDb(50_000, 121.5 * MHz, new GroundPath(2, 20, 20, 0));

        Assert.IsTrue(high > low);
    }

    [TestMethod]
    public void SeaGain_IsStrongOnLowBandLowAntennas()
    {
        var gain = P526TerrainDiffraction.SeaGainDb(30_000, 30 * MHz, 30, 5);

        Assert.IsTrue(gain > 20);
    }

    [TestMethod]
    public void SeaGain_IsSmallOnUhf()
    {
        var gain = P526TerrainDiffraction.SeaGainDb(30_000, 251 * MHz, 30, 5);

        Assert.IsTrue(gain < 1);
    }

    [TestMethod]
    public void ClearSeaPath_HasLessLossThanClearLand()
    {
        var land = P526TerrainDiffraction.ClearPathLossDb(25_000, 30 * MHz, 30, 10, 0);
        var sea = P526TerrainDiffraction.ClearPathLossDb(25_000, 30 * MHz, 30, 10, 1);

        Assert.IsTrue(sea < land);
    }

    [TestMethod]
    public void SeaPath_HasLessLossThanLand()
    {
        var land = P526TerrainDiffraction.LossDb(30_000, 30 * MHz, new GroundPath(0.5, 30, 5, 0));
        var sea = P526TerrainDiffraction.LossDb(30_000, 30 * MHz, new GroundPath(0.5, 30, 5, 1));

        Assert.IsTrue(sea < land);
    }
}
