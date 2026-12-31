using System.Collections.Generic;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NuGet.Versioning;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Tests.Helpers;

[TestClass]
public class VersionTests
{
    private sealed record TestRelease(string TagName, bool Prerelease = false, string Name = "", string HtmlUrl = "");

    private static ReleaseCandidate<TestRelease> Candidate(string tag, bool markedPrerelease = false, string name = "")
    {
        var release = new TestRelease(tag, markedPrerelease, name);
        Assert.IsTrue(ReleaseSelector.TryParseRelease(release, release.TagName, release.Prerelease, out var candidate),
            $"Expected {tag} to parse");
        return candidate;
    }

    [TestMethod]
    public void ParseTag_AcceptsFourPartVersionsAndVPrefix()
    {
        Assert.AreEqual(NuGetVersion.Parse("2.6.0.0"), AppVersion.ParseTag("2.6.0.0"));
        Assert.AreEqual(NuGetVersion.Parse("1.0.0.0"), AppVersion.ParseTag("v1.0.0.0"));
        Assert.AreEqual(NuGetVersion.Parse("2.6.0.0-rc1"), AppVersion.ParseTag("2.6.0.0-rc1"));
        Assert.IsTrue(AppVersion.ParseTag("2.6.0.0-rc1").IsPrerelease);
    }

    [TestMethod]
    public void ParseTag_RejectsInvalidTags()
    {
        Assert.IsNull(AppVersion.ParseTag(null));
        Assert.IsNull(AppVersion.ParseTag(""));
        Assert.IsNull(AppVersion.ParseTag("not-a-version"));
        Assert.IsNull(AppVersion.ParseTag("release"));
    }

    [TestMethod]
    public void Precedence_MatchesSemVer()
    {
        Assert.IsTrue(NuGetVersion.Parse("2.6.0.0-rc1").CompareTo(NuGetVersion.Parse("2.6.0.0-rc2")) < 0);
        Assert.IsTrue(NuGetVersion.Parse("2.6.0.0-rc9").CompareTo(NuGetVersion.Parse("2.6.0.0")) < 0);
        Assert.IsTrue(NuGetVersion.Parse("2.6.0.0-alpha").CompareTo(NuGetVersion.Parse("2.6.0.0-beta")) < 0);
        Assert.IsTrue(NuGetVersion.Parse("2.6.0.0-beta").CompareTo(NuGetVersion.Parse("2.6.0.0-rc1")) < 0);
        Assert.IsTrue(NuGetVersion.Parse("2.6.0.0-rc.1").CompareTo(NuGetVersion.Parse("2.6.0.0-rc.2")) < 0);
        Assert.IsTrue(NuGetVersion.Parse("2.6.0.0-rc.2").CompareTo(NuGetVersion.Parse("2.6.0.0-rc.10")) < 0);
        Assert.IsTrue(NuGetVersion.Parse("2.6.0.0-1").CompareTo(NuGetVersion.Parse("2.6.0.0-alpha")) < 0);

        // SemVer compares alphanumeric identifiers lexically, so rc10 sorts before rc2 unless dot-separated.
        Assert.IsTrue(NuGetVersion.Parse("2.6.0.0-rc10").CompareTo(NuGetVersion.Parse("2.6.0.0-rc2")) < 0);

        // build metadata does not affect precedence
        Assert.AreEqual(0, NuGetVersion.Parse("2.6.0.0+build1").CompareTo(NuGetVersion.Parse("2.6.0.0+build2")));
    }

    [TestMethod]
    public void TryParseRelease_RejectsUnparseableTag()
    {
        Assert.IsFalse(ReleaseSelector.TryParseRelease(new TestRelease("bad-tag"), "bad-tag", false, out _));
    }

    [TestMethod]
    public void TryParseRelease_SuffixedTagIsPrereleaseEvenWithoutGitHubFlag()
    {
        Assert.IsTrue(ReleaseSelector.TryParseRelease(new TestRelease("2.6.0.0-rc1"), "2.6.0.0-rc1", false, out var candidate));
        Assert.IsTrue(candidate.IsPrerelease);
        Assert.IsFalse(candidate.IsAlpha);

        Assert.IsTrue(ReleaseSelector.TryParseRelease(new TestRelease("2.6.0.0-alpha1"), "2.6.0.0-alpha1", false, out var alpha));
        Assert.IsTrue(alpha.IsPrerelease);
        Assert.IsTrue(alpha.IsAlpha);
    }

    [TestMethod]
    public void TryParseRelease_LegacyNumericPrereleaseUsesReleaseNameForAlpha()
    {
        var release = new TestRelease("2.4.0.0", Prerelease: true, Name: "ALPHA Release 2.4.0.0");
        Assert.IsTrue(ReleaseSelector.TryParseRelease(release, release.TagName, release.Prerelease, out var alpha, release.Name));
        Assert.IsTrue(alpha.IsPrerelease);
        Assert.IsTrue(alpha.IsAlpha);

        var beta = new TestRelease("2.4.0.1", Prerelease: true, Name: "BETA Release 2.4.0.1");
        Assert.IsTrue(ReleaseSelector.TryParseRelease(beta, beta.TagName, beta.Prerelease, out var betaCandidate, beta.Name));
        Assert.IsTrue(betaCandidate.IsPrerelease);
        Assert.IsFalse(betaCandidate.IsAlpha);
    }

    [TestMethod]
    public void SelectLatest_StableChannelIgnoresRcEvenIfNotFlagged()
    {
        var candidates = new List<ReleaseCandidate<TestRelease>>
        {
            Candidate("2.5.0.1"),
            Candidate("2.6.0.0-rc1", markedPrerelease: false),
        };

        var selected = ReleaseSelector.SelectLatest(candidates, includePrerelease: false, includeAlpha: false);
        Assert.AreEqual(NuGetVersion.Parse("2.5.0.1"), selected.Version);
    }

    [TestMethod]
    public void SelectLatest_BetaChannelIncludesRcButNotAlpha()
    {
        var candidates = new List<ReleaseCandidate<TestRelease>>
        {
            Candidate("2.5.0.1"),
            Candidate("2.6.0.0-rc1"),
            Candidate("2.7.0.0-alpha1"),
        };

        var beta = ReleaseSelector.SelectLatest(candidates, includePrerelease: true, includeAlpha: false);
        Assert.AreEqual(NuGetVersion.Parse("2.6.0.0-rc1"), beta.Version);

        var alpha = ReleaseSelector.SelectLatest(candidates, includePrerelease: true, includeAlpha: true);
        Assert.AreEqual(NuGetVersion.Parse("2.7.0.0-alpha1"), alpha.Version);
    }

    [TestMethod]
    public void SelectLatest_PicksHighestVersionNotFirstInList()
    {
        var candidates = new List<ReleaseCandidate<TestRelease>>
        {
            Candidate("2.6.0.0-rc.1"),
            Candidate("2.6.0.0-rc.10"),
            Candidate("2.6.0.0-rc.2"),
        };

        var selected = ReleaseSelector.SelectLatest(candidates, includePrerelease: true, includeAlpha: false);
        Assert.AreEqual(NuGetVersion.Parse("2.6.0.0-rc.10"), selected.Version);
    }

    [TestMethod]
    public void SelectLatest_StableBeatsOlderPrerelease()
    {
        var candidates = new List<ReleaseCandidate<TestRelease>>
        {
            Candidate("2.5.0.0-beta1"),
            Candidate("2.6.0.0"),
        };

        var selected = ReleaseSelector.SelectLatest(candidates, includePrerelease: true, includeAlpha: true);
        Assert.AreEqual(NuGetVersion.Parse("2.6.0.0"), selected.Version);
    }

    [TestMethod]
    public void SelectLatestPrerelease_IgnoresStableAndPicksHighestPrerelease()
    {
        var candidates = new List<ReleaseCandidate<TestRelease>>
        {
            Candidate("2.6.0.0"),
            Candidate("2.6.0.0-rc1"),
            Candidate("2.6.0.0-rc2"),
        };

        var selected = ReleaseSelector.SelectLatestPrerelease(candidates);
        Assert.AreEqual(NuGetVersion.Parse("2.6.0.0-rc2"), selected.Version);
    }

    [TestMethod]
    public void InstalledVersion_UsesProductVersionWithPrereleaseSuffix()
    {
        var installed = AppVersion.ParseInstalledVersion("2.6.0.0-rc1", "2.6.0.0");
        Assert.AreEqual(NuGetVersion.Parse("2.6.0.0-rc1"), installed);

        Assert.IsTrue(installed.CompareTo(NuGetVersion.Parse("2.6.0.0-rc2")) < 0);
        Assert.IsTrue(installed.CompareTo(NuGetVersion.Parse("2.6.0.0")) < 0);
        Assert.IsTrue(installed.CompareTo(NuGetVersion.Parse("2.6.0.0-rc1")) == 0);

        // product version missing: fall back to the numeric file version
        Assert.AreEqual(NuGetVersion.Parse("2.6.0.0"), AppVersion.ParseInstalledVersion("", "2.6.0.0"));
    }

    [TestMethod]
    public void NetworkMessage_EncodeSendsNumericProtocolVersion()
    {
        var decoded = NetworkMessage.Decode(new NetworkMessage
        {
            MsgType = NetworkMessage.MessageType.PING
        }.Encode());

        StringAssert.Matches(decoded.Version, new System.Text.RegularExpressions.Regex(@"^\d+\.\d+\.\d+\.\d+$"));
        Assert.AreEqual(UpdaterChecker.ProtocolVersion, decoded.Version);
    }
}
