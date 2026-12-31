using NuGet.Versioning;
using System;
using System.Collections.Generic;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;

/// <summary>A GitHub release whose tag parsed as a SemVer version.</summary>
public sealed class ReleaseCandidate<T>
{
    public T Release { get; init; }
    public NuGetVersion Version { get; init; }
    public bool IsPrerelease { get; init; }
    public bool IsAlpha { get; init; }
}

/// <summary>
/// Parses release tags and selects update candidates using SemVer 2.0 precedence
/// (via NuGetVersion, which also accepts SRS's four-part numeric versions).
/// </summary>
public static class ReleaseSelector
{
    /// <summary>
    /// Parses a release tag. A release counts as a prerelease if either its tag has a prerelease
    /// suffix or GitHub flags it as a prerelease, so a suffixed tag published without the GitHub
    /// flag is never offered as stable. Returns false if the tag is not a valid version.
    /// </summary>
    public static bool TryParseRelease<T>(T release, string tagName, bool markedPrerelease,
        out ReleaseCandidate<T> candidate, string releaseName = null)
    {
        candidate = null;
        var version = AppVersion.ParseTag(tagName);
        if (version == null)
            return false;

        var isPrerelease = version.IsPrerelease || markedPrerelease;
        candidate = new ReleaseCandidate<T>
        {
            Release = release,
            Version = version,
            IsPrerelease = isPrerelease,
            IsAlpha = isPrerelease && (IsAlphaVersion(version) || IsAlphaName(releaseName))
        };
        return true;
    }

    private static bool IsAlphaVersion(NuGetVersion version)
    {
        foreach (var label in version.ReleaseLabels)
        {
            if (label.IndexOf("alpha", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }

        return false;
    }

    // Legacy prereleases used a numeric tag with the channel in the GitHub release title (e.g. "ALPHA Release ...").
    private static bool IsAlphaName(string releaseName)
    {
        return !string.IsNullOrWhiteSpace(releaseName) &&
               releaseName.IndexOf("alpha", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    /// <summary>
    /// Selects the newest release allowed by the update channel. Stable releases are always allowed;
    /// prereleases require <paramref name="includePrerelease"/>; alpha prereleases require
    /// <paramref name="includeAlpha"/> as well.
    /// </summary>
    public static ReleaseCandidate<T> SelectLatest<T>(IEnumerable<ReleaseCandidate<T>> candidates,
        bool includePrerelease, bool includeAlpha)
    {
        ReleaseCandidate<T> best = null;
        foreach (var candidate in candidates)
        {
            if (candidate.IsPrerelease)
            {
                if (!includePrerelease)
                    continue;
                if (candidate.IsAlpha && !includeAlpha)
                    continue;
            }

            if (best == null || candidate.Version.CompareTo(best.Version) > 0)
                best = candidate;
        }

        return best;
    }

    /// <summary>Selects the newest prerelease of any kind (alpha, beta, rc).</summary>
    public static ReleaseCandidate<T> SelectLatestPrerelease<T>(IEnumerable<ReleaseCandidate<T>> candidates)
    {
        ReleaseCandidate<T> best = null;
        foreach (var candidate in candidates)
        {
            if (!candidate.IsPrerelease)
                continue;

            if (best == null || candidate.Version.CompareTo(best.Version) > 0)
                best = candidate;
        }

        return best;
    }
}
