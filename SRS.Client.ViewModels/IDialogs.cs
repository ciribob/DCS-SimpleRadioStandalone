using System.Threading.Tasks;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>What view models need from the desktop. Each user interface has its own.</summary>
public interface IDialogs
{
    Task ShowErrorAsync(string title, string text);

    /// <summary>Asks a yes or no question. No is the safe answer.</summary>
    Task<bool> AskAsync(string title, string text);

    /// <summary>Opens a file or web page in the program the user has for it.</summary>
    void Open(string target);
}