using System.Threading.Tasks;
using Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Utils;

/// <summary>Finds releases on GitHub and installs them with SRS-AutoUpdater.exe.</summary>
public sealed class GitHubUpdates : IUpdates
{
    public async Task<Update> FindAsync(bool betaAllowed)
    {
        var found = await Task.Run(() => UpdaterChecker.Instance.CheckForUpdateAsync(betaAllowed));
        return found.UpdateAvailable ? new Update(found.Branch, found.Url) : null;
    }

    public bool Install(Update update)
    {
        return UpdaterChecker.Instance.LaunchUpdater(update.Branch == "beta");
    }
}