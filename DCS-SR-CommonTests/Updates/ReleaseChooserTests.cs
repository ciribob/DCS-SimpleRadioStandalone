using System;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Updates;

[TestClass]
public class ReleaseChooserTests
{
    private static readonly PublishedRelease[] Releases =
    {
        new("2.3.0.0", false, "stable-2.3"), new("v2.4.0.0", false, "stable-2.4"), new("2.5.0.0", true, "beta-2.5"),
        new("2.4.5.0", true, "beta-2.4.5"), new("nightly", true, "nonsense")
    };

    [TestMethod]
    [DataRow("2.3.0.0", false, true, "stable", "stable-2.4", DisplayName = "newer stable")]
    [DataRow("2.3.0.0", true, true, "beta", "beta-2.5", DisplayName = "newer beta, if wanted")]
    [DataRow("2.4.0.0", false, false, "stable", "stable-2.4", DisplayName = "latest stable")]
    [DataRow("2.4.0.0", true, true, "beta", "beta-2.5", DisplayName = "latest stable, betas wanted")]
    [DataRow("2.5.0.0", true, false, "beta", "beta-2.5", DisplayName = "latest beta")]
    [DataRow("2.5.0.0", false, false, "stable", "stable-2.4", DisplayName = "beta, but no longer wanted")]
    [DataRow("9.0.0.0", true, false, "stable", "stable-2.4", DisplayName = "development build")]
    public void PicksTheRightRelease(string current, bool beta, bool available, string branch, string url)
    {
        var result = ReleaseChooser.Choose(Version.Parse(current), Releases, beta);
        Assert.IsFalse(result.Error);
        Assert.AreEqual(available, result.UpdateAvailable);
        Assert.AreEqual(branch, result.Branch);
        Assert.AreEqual(url, result.Url);
        Assert.AreEqual(branch == "beta", result.Beta);
    }

    [TestMethod]
    public void AnOldBetaIsNotOfferedOverANewerStableRelease() // was known bug #45
    {
        PublishedRelease[] releases = { new("2.5.0.0", true, "beta-2.5"), new("2.6.0.0", false, "stable-2.6") };
        var result = ReleaseChooser.Choose(new Version(2, 4, 0, 0), releases, true);
        Assert.IsTrue(result.UpdateAvailable);
        Assert.AreEqual("stable-2.6", result.Url);
    }

    [TestMethod]
    public void NoReleasesIsAnErrorNotAnUpdate()
    {
        var result = ReleaseChooser.Choose(new Version(2, 4, 0, 0), Array.Empty<PublishedRelease>(), false);
        Assert.IsTrue(result.Error);
        Assert.IsFalse(result.UpdateAvailable);
    }
}
