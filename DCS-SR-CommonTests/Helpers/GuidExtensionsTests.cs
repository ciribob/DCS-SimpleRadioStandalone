using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Helpers;

[TestClass]
public class GuidExtensionsTests
{
    [TestMethod]
    public void DeterministicHash_IsStableForSameGuidAndDomain()
    {
        var guid = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");

        var first = guid.DeterministicHash(0x517CC1B727220A95UL);
        var second = guid.DeterministicHash(0x517CC1B727220A95UL);

        Assert.AreEqual(first, second);
    }

    [TestMethod]
    public void DeterministicHash_ChangesWithDomainAndGuid()
    {
        var guid = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
        var otherGuid = Guid.Parse("7c9e6679-7425-40de-944b-e07fc1f90ae7");

        var baseline = guid.DeterministicHash(0x517CC1B727220A95UL);

        Assert.AreNotEqual(baseline, guid.DeterministicHash(0xA0761D6478BD642FUL));
        Assert.AreNotEqual(baseline, otherGuid.DeterministicHash(0x517CC1B727220A95UL));
    }
}
