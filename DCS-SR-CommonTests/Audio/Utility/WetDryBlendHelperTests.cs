using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Audio.Utility;

[TestClass]
public class WetDryBlendHelperTests
{
    [TestMethod]
    public void Blend_ClampsMixAtEndpoints()
    {
        var dry = new[] { 1f, -2f, 0.5f };
        var wet = new[] { -3f, 4f, 0f };
        var destination = new float[dry.Length];

        WetDryBlendHelper.Blend(dry, wet, 0f, destination);
        CollectionAssert.AreEqual(dry, destination);

        WetDryBlendHelper.Blend(dry, wet, -1f, destination);
        CollectionAssert.AreEqual(dry, destination);

        WetDryBlendHelper.Blend(dry, wet, 1f, destination);
        CollectionAssert.AreEqual(wet, destination);

        WetDryBlendHelper.Blend(dry, wet, 2f, destination);
        CollectionAssert.AreEqual(wet, destination);
    }

    [TestMethod]
    public void Blend_InterpolatesLinearlyForIntermediateMix()
    {
        var dry = new[] { -1f, 0f, 0.25f, 2f };
        var wet = new[] { 3f, -2f, 1.25f, -4f };
        var destination = new float[dry.Length];

        foreach (var mix in new[] { 0.01f, 0.1f, 0.5f })
        {
            WetDryBlendHelper.Blend(dry, wet, mix, destination);

            for (var i = 0; i < dry.Length; i++)
            {
                var expected = dry[i] + mix * (wet[i] - dry[i]);
                Assert.AreEqual(expected, destination[i], 1e-6f, $"Sample {i} at mix {mix}");
            }
        }
    }

    [TestMethod]
    public void Blend_InvalidMixFallsBackToDry()
    {
        var dry = new[] { 1f, -2f };
        var wet = new[] { -3f, 4f };
        var destination = new float[dry.Length];

        WetDryBlendHelper.Blend(dry, wet, float.NaN, destination);

        CollectionAssert.AreEqual(dry, destination);
    }

    [TestMethod]
    public void Blend_MismatchedBufferLengths_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            WetDryBlendHelper.Blend(new float[2], new float[3], 0.5f, new float[2]));
    }
}
