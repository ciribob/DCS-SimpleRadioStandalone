using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using SRS.Audio.Utility;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Helpers;

[TestClass]
public class PCM16Tests
{
    [TestMethod]
    public void ConversionTestByteShortArray()
    {
        var bytes = new byte[] { 255, 253, 102, 0, 5, 0, 0, 0 };

        var shorts = PCM16.ByteArrayToShortArray(bytes);

        var result = PCM16.ShortArrayToByteArray(shorts);

        var query = bytes.Where((b, i) => b == result[i]);

        Assert.AreEqual(bytes.Length, query.Count());
    }

    [TestMethod]
    public void ConversionTestShortByteArray()
    {
        var shorts = new short[] { 1, short.MaxValue, short.MinValue, 0 };

        var bytes = PCM16.ShortArrayToByteArray(shorts);

        var result = PCM16.ByteArrayToShortArray(bytes);

        var query = shorts.Where((b, i) => b == result[i]);

        Assert.AreEqual(shorts.Length, query.Count());
    }

    [TestMethod]
    public void ConversionShortToBytes()
    {
        var shorts = new short[] { 1, short.MaxValue, short.MinValue, 0 };

        foreach (var shortTest in shorts)
        {
            byte byte1;
            byte byte2;
            PCM16.FromShort(shortTest, out byte1, out byte2);

            var converted = BitConverter.GetBytes(shortTest);

            Assert.AreEqual(byte1, converted[0]);
            Assert.AreEqual(byte2, converted[1]);

            //convert back
            Assert.AreEqual(shortTest, PCM16.ToShort(byte1, byte2));
        }
    }

    //
    //        [TestMethod()]
    //        public void FromShortTest()
    //        {
    //
    //            Assert.Fail();
    //        }
}