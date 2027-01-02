using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NuGet.Versioning;
using SRS.Updates;

namespace SRS.Client.Tests.Updates;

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
        var result = ReleaseChooser.Choose(NuGetVersion.Parse(current), Releases, beta);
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
        var result = ReleaseChooser.Choose(new NuGetVersion("2.4.0.0"), releases, true);
        Assert.IsTrue(result.UpdateAvailable);
        Assert.AreEqual("stable-2.6", result.Url);
    }

    [TestMethod]
    [DataRow("2.5.0.1", "2.6.0-rc.1", true)]
    [DataRow("2.5.100.2", "2.6.0-rc.1", true)]
    [DataRow("2.6.0-rc.1", "2.6.0-rc.2", true)]
    [DataRow("2.6.0-rc.2", "2.6.0-rc.10", true)]
    [DataRow("2.6.0-rc.10", "v2.6.0", true)]
    [DataRow("2.6.0", "2.6.0-rc.10", false)]
    [DataRow("2.6.0+abcdef", "2.6.0", false)]
    [DataRow("2.6.0.0", "2.6.0", false)]
    public void VersionsAreComparedAsInSemVer(string current, string released, bool newer)
    {
        var result = ReleaseChooser.Choose(ReleaseChooser.ParseTag(current)!, [new PublishedRelease(released, false, "page")], true);
        Assert.AreEqual(newer, result.UpdateAvailable);
    }

    [TestMethod]
    public void AReleaseCandidateNeverReachesThoseWhoDontWantBetas()
    {
        PublishedRelease[] releases = [new("2.5.0.1", false, "stable"), new("2.6.0-rc.1", false, "not marked on GitHub")];
        Assert.IsFalse(ReleaseChooser.Choose(new NuGetVersion("2.5.0.1"), releases, false).UpdateAvailable);
        Assert.AreEqual("2.6.0-rc.1", ReleaseChooser.Choose(new NuGetVersion("2.5.0.1"), releases, true).Version);
    }

    [TestMethod]
    [DataRow(false, false, "2.5.0.1")]
    [DataRow(true, false, "2.6.0-rc.10")]
    [DataRow(false, true, "2.8.0.0")]
    public void TheAutoUpdaterTakesTheNewestOfItsKind(bool beta, bool alpha, string expected)
    {
        PublishedRelease[] releases =
        [
            new("2.6.0-rc.10", true, ""), new("2.6.0-rc.2", true, ""), new("2.5.0.1", false, ""), new("2.7.0-alpha.1", true, ""),
            new("2.8.0.0", true, "", "ALPHA Release 2.8.0.0"), new("nightly", true, "")
        ];
        Assert.AreEqual(expected, releases[ReleaseChooser.Newest(releases, beta, alpha)!.Value].Tag);
        Assert.IsNull(ReleaseChooser.Newest([], beta, alpha));
    }

    [TestMethod]
    public void AnInstalledServerIsReadByItsFullVersion()
    {
        Assert.AreEqual(new NuGetVersion("2.6.0-rc.1"), ReleaseChooser.ParseInstalled("2.6.0-rc.1", "2.6.0.0"));
        Assert.AreEqual(new NuGetVersion("2.6.0"), ReleaseChooser.ParseInstalled("", "2.6.0.0"));
        Assert.IsNull(ReleaseChooser.ParseInstalled(null, "release"));
    }

    [TestMethod]
    public void NoReleasesIsAnErrorNotAnUpdate()
    {
        var result = ReleaseChooser.Choose(new NuGetVersion("2.4.0.0"), Array.Empty<PublishedRelease>(), false);
        Assert.IsTrue(result.Error);
        Assert.IsFalse(result.UpdateAvailable);
    }
}
