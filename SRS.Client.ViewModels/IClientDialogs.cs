using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>What the main window has to tell or ask the user. The words are up to the user interface.</summary>
public interface IClientDialogs : ISettingsDialogs
{
    /// <summary>The game is on another server than this client. Yes means changing to the server of the game.</summary>
    Task<bool> AskToSwitchServerAsync(string advertised, string current);

    Task ShowInvalidAddressAsync();

    /// <param name="serverVersion">Null when the server doesn't say.</param>
    Task ShowIncompatibleServerAsync(string serverVersion);

    /// <summary>The own voice goes to the speakers: users will hear themselves with a delay.</summary>
    Task ShowSameDeviceWarningAsync();

    Task ShowAudioProblemAsync();

    /// <returns>Null when the user gives up.</returns>
    Task<string> AskFolderAsync(string start);

    Task<UpdateAnswer> AskToUpdateAsync(Update update);

    /// <summary>It couldn't be installed. The page to download it opens next.</summary>
    Task ShowUpdateFailedAsync();
}