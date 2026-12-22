using System;
using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>What the settings and controls pages have to tell or ask the user.</summary>
public interface ISettingsDialogs : IDialogs
{
    Task ShowRestartForControlsAsync();
    Task ShowRestartForControllersAsync();
    Task<bool> AskToRequireAdminAsync();
    Task<bool> AskToDeleteProfileAsync(string name);

    /// <param name="renaming">The name now, or null for a new profile.</param>
    /// <param name="isTaken">Whether another profile has a name. The user has to choose another one then.</param>
    /// <returns>A name from <see cref="Common.Settings.ProfileStore.CleanName" />, or null for none.</returns>
    Task<string> AskProfileNameAsync(string renaming, Func<string, bool> isTaken);

    /// <summary>Saves where this program is, for the scripts of the game, and says so.</summary>
    Task SaveFolderAsync();

    /// <summary>Before all devices are looked for again.</summary>
    Task ShowRescanAsync();
}