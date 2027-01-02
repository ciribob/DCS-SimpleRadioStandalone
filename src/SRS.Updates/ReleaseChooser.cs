using System;
using System.Collections.Generic;
using System.Linq;
using NLog;
using NuGet.Versioning;

namespace SRS.Updates;

/// <summary>A release as published, tagged with its version, such as 2.6.0, 2.6.0-rc.1 or 2.5.0.1.</summary>
/// <param name="Name">Its title. The alphas of older versions say so only there.</param>
internal readonly record struct PublishedRelease(string Tag, bool Prerelease, string Url, string Name = "");

/// <summary>Decides which published release is the newest for somebody, by the rules of semantic versioning.</summary>
internal static class ReleaseChooser
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    /// <summary>What the client or server tells about updates.</summary>
    public static UpdateResult Choose(NuGetVersion current, IEnumerable<PublishedRelease> releases, bool betaAllowed)
    {
        var candidates = Parse(releases);
        var stable = Newest(candidates.Where(candidate => !candidate.IsPrerelease));
        var beta = Newest(candidates.Where(candidate => candidate.IsPrerelease));

        // the auto updater installs whichever is newest, so offer that
        var newest = betaAllowed ? Newest(candidates) : stable;
        if (newest != null && newest.Version > current) return Result(newest, true);

        if (betaAllowed && beta != null && beta.Version == current)
        {
            Logger.Warn($"Running latest beta version: {current}");
            return Result(beta, false);
        }

        // nothing to compare with
        if (stable == null) return UpdateResult.Failed;

        Logger.Warn(stable.Version == current
            ? $"Running latest stable version: {current}"
            : $"Running development version: {current}");
        return Result(stable, false);
    }

    /// <summary>What the auto updater installs.</summary>
    /// <param name="betaAllowed">Betas and release candidates as well.</param>
    /// <param name="alphaAllowed">Everything.</param>
    /// <returns>Its place in the list, or null.</returns>
    public static int? Newest(IReadOnlyList<PublishedRelease> releases, bool betaAllowed, bool alphaAllowed)
    {
        return Newest(Parse(releases).Where(candidate =>
            !candidate.IsPrerelease || alphaAllowed || (betaAllowed && !candidate.IsAlpha)))?.Index;
    }

    /// <summary>With or without a v in front.</summary>
    /// <returns>Null if it isn't a version.</returns>
    public static NuGetVersion? ParseTag(string? tag)
    {
        tag = tag?.Trim() ?? "";
        if (tag.Length > 1 && tag[0] is 'v' or 'V' && char.IsDigit(tag[1])) tag = tag[1..];
        return NuGetVersion.TryParse(tag, out var version) ? version : null;
    }

    /// <param name="productVersion">The full version of a program.</param>
    /// <param name="fileVersion">Its version in numbers, for when there is no other.</param>
    public static NuGetVersion? ParseInstalled(string? productVersion, string? fileVersion)
    {
        return ParseTag(productVersion) ?? ParseTag(fileVersion);
    }

    private static List<Candidate> Parse(IEnumerable<PublishedRelease> releases)
    {
        var candidates = new List<Candidate>();
        foreach (var (release, index) in releases.Select((release, index) => (release, index)))
            if (ParseTag(release.Tag) is { } version)
                candidates.Add(new Candidate(release, version, index));
            else
                Logger.Warn($"Failed to parse GitHub release version {release.Tag}");
        return candidates;
    }

    private static Candidate? Newest(IEnumerable<Candidate> candidates)
    {
        return candidates.MaxBy(candidate => candidate.Version);
    }

    private static UpdateResult Result(Candidate release, bool available)
    {
        return new UpdateResult
        {
            Beta = release.IsPrerelease,
            Branch = release.IsPrerelease ? "beta" : "stable",
            UpdateAvailable = available,
            Version = release.Version.ToFullString(),
            Url = release.Release.Url
        };
    }

    private sealed record Candidate(PublishedRelease Release, NuGetVersion Version, int Index)
    {
        // either is enough: a release candidate that isn't marked as one on GitHub must not reach everybody
        public bool IsPrerelease => Version.IsPrerelease || Release.Prerelease;

        public bool IsAlpha => IsPrerelease && Version.ReleaseLabels.Append(Release.Name)
            .Any(text => text?.Contains("alpha", StringComparison.OrdinalIgnoreCase) == true);
    }
}
