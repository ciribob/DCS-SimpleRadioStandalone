using System;
using System.Collections.Generic;
using NLog;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;

/// <summary>A release as published, tagged with its version.</summary>
public readonly record struct PublishedRelease(string Tag, bool Prerelease, string Url);

/// <summary>Decides whether any published release is newer than the running version.</summary>
public static class ReleaseChooser
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    public static UpdateResult Choose(Version current, IEnumerable<PublishedRelease> releases, bool betaAllowed)
    {
        var stable = (Version: new Version(), Url: (string)null);
        var beta = (Version: new Version(), Url: (string)null);

        foreach (var release in releases)
        {
            if (!Version.TryParse(release.Tag.Replace("v", ""), out var version))
            {
                Logger.Warn($"Failed to parse GitHub release version {release.Tag}");
                continue;
            }

            if (release.Prerelease && version > beta.Version)
                beta = (version, release.Url);
            else if (!release.Prerelease && version > stable.Version)
                stable = (version, release.Url);
        }

        // the auto updater installs whichever is newest, so offer that
        if (betaAllowed && beta.Version > current && beta.Version > stable.Version) return Result(beta, true, true);
        if (stable.Version > current) return Result(stable, false, true);

        if (betaAllowed && beta.Version == current)
        {
            Logger.Warn($"Running latest beta version: {current}");
            return Result(beta, true, false);
        }

        // nothing to compare with
        if (stable.Url == null) return UpdateResult.Failed;

        Logger.Warn(stable.Version == current
            ? $"Running latest stable version: {current}"
            : $"Running development version: {current}");
        return Result(stable, false, false);
    }

    private static UpdateResult Result((Version Version, string Url) release, bool beta, bool available)
    {
        return new UpdateResult
        {
            Beta = beta,
            Branch = beta ? "beta" : "stable",
            UpdateAvailable = available,
            Version = release.Version,
            Url = release.Url
        };
    }
}
