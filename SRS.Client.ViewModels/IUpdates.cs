using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <param name="Branch">"stable" or "beta".</param>
/// <param name="Page">The address where users can download it themselves.</param>
public sealed record Update(string Branch, string Page);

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
    Task<Update> FindAsync(bool betaAllowed);

    /// <summary>Starts the installation, which may wait until the game is closed.</summary>
    /// <returns>Whether it could start.</returns>
    bool Install(Update update);
}