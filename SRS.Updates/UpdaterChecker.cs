using NLog;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;

public class UpdaterChecker
{
    private static readonly Logger _logger = LogManager.GetCurrentClassLogger();

    private static readonly TimeSpan MaximumWait = TimeSpan.FromMinutes(1);

    public static UpdaterChecker Instance { get; } = new();

    // Constructor passes version to base for GitHubClient initialization
    private UpdaterChecker() { }

    public async Task<UpdateResult> CheckForUpdateAsync(bool checkForBetaUpdates)
    {
        var currentVersion = Version.Parse(SRSVersion.Current);
#if DEBUG
        return new()
        {
            Branch = "stable",
            Version = currentVersion,
        };
#else
        try
        {
            // GitHub can ask us to wait for up to an hour. Long enough for a slow connection: nothing waits for this
            using var enough = new CancellationTokenSource(MaximumWait);
            var releases = await GitHubUpdater.GetAllReleasesAsync(null, SRSVersion.Current, cancellationToken: enough.Token)
                .WaitAsync(enough.Token);

            return ReleaseChooser.Choose(currentVersion,
                releases.Select(r => new PublishedRelease(r.TagName, r.Prerelease, r.HtmlUrl)), checkForBetaUpdates);
        }
        catch (Exception ex)
        {
            _logger.Error(ex, "Failed to check for updated version");
            return UpdateResult.Failed;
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
    public Version Version { get; set; }
    public string Url { get; set; }
    public bool Beta { get; set; }
    public bool Error { get; set; }

    /// <summary>GitHub could not be asked, or had no answer.</summary>
    public static UpdateResult Failed => new() { Branch = "unknown", Error = true };
}