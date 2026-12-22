namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>The windows that the main window opens, and closes when they are open.</summary>
public interface IClientWindows
{
    void ToggleRadioOverlay();
    void ToggleAwacsOverlay();
    void ToggleServerSettings();
    void ToggleClientList();
}