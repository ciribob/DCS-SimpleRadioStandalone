using SRS.Client.ViewModels;
using SRS.Settings.Input;

namespace SRS.Client.Desktop;

/// <summary>The windows of a desktop client: keys open them too, and they close with the program.</summary>
public interface IDesktopWindows : IClientWindows
{
    /// <summary>A key went down. From any thread.</summary>
    void Press(InputBinding key);

    void CloseAll();
}
