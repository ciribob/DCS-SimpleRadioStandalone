using System;
using System.Threading.Tasks;
using NLog;

namespace SRS.Updates;

/// <param name="Branch">"stable" or "beta".</param>
/// <param name="Page">The address where users can download it themselves.</param>
/// <param name="CanInstall">Whether <see cref="IUpdates.Install" /> can work here. Without it there is only the page.</param>
public sealed record Update(string Branch, string Page, bool CanInstall = true);

public enum UpdateAnswer
{
    Later,
    Install,
    ShowPage
}

/// <summary>Finds and installs new releases of this program.</summary>
public interface IUpdates
{
    /// <returns>Null when there is nothing newer, or nobody could be asked.</returns>
    Task<Update?> FindAsync(bool betaAllowed);

    /// <summary>Starts the installation, which may wait until the game is closed.</summary>
    /// <returns>Whether it could start.</returns>
    bool Install(Update update);
}

/// <summary>Asks the user about an update. The words are up to the user interface.</summary>
public interface IUpdateDialogs
{
    Task<UpdateAnswer> AskToUpdateAsync(Update update);

    /// <summary>It couldn't be installed. The page to download it opens next.</summary>
    Task ShowUpdateFailedAsync();
}

/// <summary>Offers a new release to the user.</summary>
public static class UpdateOffer
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    /// <summary>Doesn't throw. It can take several seconds, so nothing should wait for it.</summary>
    /// <returns>The page to open now, or null.</returns>
    public static async Task<string?> MakeAsync(IUpdates updates, bool betaAllowed, IUpdateDialogs dialogs)
    {
        try
        {
            if (await updates.FindAsync(betaAllowed) is not { } update) return null;

            var answer = await dialogs.AskToUpdateAsync(update);
            if (answer == UpdateAnswer.Later) return null;
            if (answer == UpdateAnswer.ShowPage) return update.Page;
            if (TryInstall(updates, update)) return null;

            await dialogs.ShowUpdateFailedAsync();
            return update.Page;
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Could not offer an update");
            return null;
        }
    }

    private static bool TryInstall(IUpdates updates, Update update)
    {
        try
        {
            return updates.Install(update);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Could not start the update");
            return false;
        }
    }
}