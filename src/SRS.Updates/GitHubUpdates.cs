using System.Threading.Tasks;

namespace SRS.Updates;

/// <summary>Finds releases on GitHub and installs them with SRS-AutoUpdater.exe.</summary>
public sealed class GitHubUpdates : IUpdates
{
    public async Task<Update?> FindAsync(bool betaAllowed)
    {
        var found = await Task.Run(() => UpdaterChecker.CheckForUpdateAsync(betaAllowed));
        return found.UpdateAvailable ? new Update(found.Branch, found.Url!, UpdaterChecker.FindUpdater() != null) : null;
    }

    public bool Install(Update update)
    {
        return UpdaterChecker.LaunchUpdater(update.Branch == "beta");
    }
}