using NLog;
using NuGet.Versioning;
using Octokit;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;

public class UpdaterChecker
{
    public static readonly string MINIMUM_PROTOCOL_VERSION = "1.9.0.0";

    // DCS loads lua-srs.dll as a native DLL, which has no entry assembly: it calls SetHostVersion instead.
    // Full display version for UI and logs (e.g. 2.6.0-rc.1), including any SemVer suffix.
    public static string FullVersion { get; private set; } = AppVersion.FullVersion(Assembly.GetEntryAssembly());

    // Four-part numeric version (e.g. 2.6.0.0) sent over the wire. Never include the prerelease suffix here:
    // older clients and servers parse this with System.Version.
    public static string ProtocolVersion { get; private set; } = AppVersion.WireProtocolVersion(Assembly.GetEntryAssembly());

    /// <summary>For a native host with no entry assembly: report this assembly's version instead.</summary>
    public static void SetHostVersion(Assembly hostAssembly)
    {
        FullVersion = AppVersion.FullVersion(hostAssembly);
        ProtocolVersion = AppVersion.WireProtocolVersion(hostAssembly);
    }

    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();

    public static UpdaterChecker Instance { get; } = new();

    // Constructor passes version to base for GitHubClient initialization
    private UpdaterChecker() { }

    public async Task<UpdateResult> CheckForUpdateAsync(bool checkForBetaUpdates)
    {
        var currentVersion = AppVersion.ParseVersion(FullVersion) ?? AppVersion.ParseVersion(AppVersion.Fallback);
#if DEBUG
        return new()
        {
            Branch = "stable",
            Version = currentVersion,
        };
#else
        try
        {
            // Get all releases using the new static helper
            var releases = await GitHubUpdater.GetAllReleasesAsync(null, ProtocolVersion);

            var candidates = new List<ReleaseCandidate<Release>>();
            foreach (var release in releases)
            {
                if (ReleaseSelector.TryParseRelease(release, release.TagName, release.Prerelease, out var candidate, release.Name))
                    candidates.Add(candidate);
                else
                    _logger.Warn($"Failed to parse GitHub release version {release.TagName}");
            }

            var latestStable = ReleaseSelector.SelectLatest(candidates, includePrerelease: false, includeAlpha: false);
            var latestBeta = ReleaseSelector.SelectLatestPrerelease(candidates);

            // Beta channel: offer whichever of the newest stable and newest prerelease is greatest by SemVer precedence
            if (checkForBetaUpdates)
            {
                var newest = ReleaseSelector.SelectLatest(
                    new[] { latestStable, latestBeta }.Where(candidate => candidate != null),
                    includePrerelease: true, includeAlpha: true);

                if (newest != null && newest.Version.CompareTo(currentVersion) > 0)
                {
                    var beta = newest.IsPrerelease;
                    return new()
                    {
                        Beta = beta,
                        Branch = beta ? "beta" : "stable",
                        UpdateAvailable = true,
                        Version = newest.Version,
                        Url = newest.Release.HtmlUrl,
                        Error = false
                    };
                }
            }
            else if (latestStable != null && latestStable.Version.CompareTo(currentVersion) > 0)
            {
                return new()
                {
                    Beta = false,
                    Branch = "stable",
                    UpdateAvailable = true,
                    Version = latestStable.Version,
                    Url = latestStable.Release.HtmlUrl,
                    Error = false
                };
            }

            if (checkForBetaUpdates && latestBeta != null && latestBeta.Version.CompareTo(currentVersion) == 0)
            {
                _logger.Warn($"Running latest beta version: {currentVersion}");
                return new()
                {
                    Beta = true,
                    Branch = "beta",
                    UpdateAvailable = false,
                    Version = latestBeta.Version,
                    Url = latestBeta.Release.HtmlUrl,
                    Error = false
                };
            }

            if (latestStable != null && latestStable.Version.CompareTo(currentVersion) == 0)
            {
                _logger.Warn($"Running latest stable version: {currentVersion}");
                return new()
                {
                    Beta = false,
                    Branch = "stable",
                    UpdateAvailable = false,
                    Version = latestStable.Version,
                    Url = latestStable.Release.HtmlUrl,
                    Error = false
                };
            }

            _logger.Warn($"Running development version: {currentVersion}");
            return new()
            {
                Beta = false,
                Branch = "stable",
                UpdateAvailable = false,
                Version = latestStable?.Version,
                Url = latestStable?.Release.HtmlUrl,
                Error = false
            };
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to check for updated version");
            return new()
            {
                Beta = false,
                Branch = "unknown",
                UpdateAvailable = false,
                Version = null,
                Url = null,
                Error = true
            };
        }
#endif
    }

    private bool IsDCSRunning()
    {
        foreach (var clsProcess in Process.GetProcesses())
            if (clsProcess.ProcessName.ToLower().Trim().Equals("dcs"))
                return true;

        return false;
    }

    public bool LaunchUpdater(bool beta)
    {
        if (!OperatingSystem.IsWindows())
            return false;

        var location = AppDomain.CurrentDomain.BaseDirectory;
        var autoUpdatePath = "";

        if (File.Exists(Path.Combine(location, "../SRS-AutoUpdater.exe")))
        {
            autoUpdatePath = Path.Combine(location, "../SRS-AutoUpdater.exe");
        }
        else if (File.Exists(Path.Combine(location, "SRS-AutoUpdater.exe")))
        {
            autoUpdatePath = Path.Combine(location, "SRS-AutoUpdater.exe");
        }
        else
        {
            _logger.Error("Unable to find SRS-AutoUpdater.exe");
            return false;
        }


        Task.Run(async Task () =>
        {
            while (IsDCSRunning())
            {
                await Task.Delay(TimeSpan.FromSeconds(5));
            }

#pragma warning disable CA1416
            var principal = new WindowsPrincipal(WindowsIdentity.GetCurrent());
#pragma warning restore CA1416
#pragma warning disable CA1416
            var hasAdministrativeRight = principal.IsInRole(WindowsBuiltInRole.Administrator);
#pragma warning restore CA1416

            if (!hasAdministrativeRight)
            {
                var startInfo = new ProcessStartInfo
                {
                    UseShellExecute = true,
                    WorkingDirectory = location,
                    FileName = autoUpdatePath,
                    Verb = "runas"
                };

                if (beta) startInfo.Arguments = "-beta";

                try
                {
                    var p = Process.Start(startInfo);
                }
                catch (Win32Exception)
                {
                    //TODO sort this out with a callback
                    // MessageBox.Show(
                    //     "SRS Auto Update Requires Admin Rights",
                    //     "UAC Error", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
            else
            {
                if (beta)
                    Process.Start(new ProcessStartInfo(autoUpdatePath, "-beta")
                        { UseShellExecute = true });
                else
                    Process.Start(new ProcessStartInfo(autoUpdatePath)
                        { UseShellExecute = true });
            }
        });

        return true;
    }
}

public struct UpdateResult
{
    public bool UpdateAvailable { get; set; }
    public string Branch { get; set; }
    public NuGetVersion Version { get; set; }
    public string Url { get; set; }
    public bool Beta { get; set; }
    public bool Error { get; set; }
}