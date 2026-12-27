namespace SRS.Client.ViewModels;

/// <summary>
///     Everything the view models say, in English. Each user interface passes in its own translation. {0} and {1} are filled in.
/// </summary>
public sealed record ClientWords
{
    // ---- overlays
    public string NoRadio { get; init; } = "No Radio";
    public string Unknown { get; init; } = "Unknown";
    public string Intercom { get; init; } = "INTERCOM";
    public string NoIntercom { get; init; } = "NO INTERCOM";
    public string DataLink { get; init; } = "DL";
    public string Off { get; init; } = "OFF";
    public string HotasControls { get; init; } = "HOTAS Controls";
    public string CockpitControls { get; init; } = "Cockpit Controls";
    public string SimultaneousOn { get; init; } = "Simul. Transmission ON";
    public string SimultaneousOff { get; init; } = "Simul. Transmission OFF";
    public string AvailableInCockpit { get; init; } = "Available in Cockpit";
    public string DisabledInSRS { get; init; } = "- Disabled in SRS";
    public string OverlayOnly { get; init; } = "Not Available - SRS Overlay Controls Only";
    public string NotAvailable { get; init; } = "Not Available";
    public string NoAircraft { get; init; } = "None";
    public string NoCrew { get; init; } = "Disabled";
    public string PresetFileCreated { get; init; } = "Created Preset File";
    public string OpenPresetFile { get; init; } = "Created presets file at path:\n {0} \n\nOpen the file?";

    // ---- profiles and favourites
    public string Error { get; init; } = "Error";
    public string PasswordRefused { get; init; } = "The server didn't accept the password for External AWACS mode.";
    public string ProfileNotOpened { get; init; } = "The profile could not be opened. The log says why.";
    public string ProfileNotCopied { get; init; } = "The profile could not be copied. The log says why.";
    public string DefaultProfileNotRenamed { get; init; } = "Cannot rename the default input!";
    public string DefaultProfileNotDeleted { get; init; } = "Cannot delete the default input!";
    public string Favourites { get; init; } = "Favourite servers";
    public string FavouritesNotLoaded { get; init; } = "Failed to load favourite servers: {0}";
    public string FavouritesNotSavedTitle { get; init; } = "Favourite server save failure";
    public string FavouritesNotSaved { get; init; } = "Failed to save favourite servers. Please check logs for details.";

    // ---- sound devices
    public string SavedDeviceMissing { get; init; } = "{0} - saved device not connected";
    public string InputError { get; init; } = "Audio Input Error";
    public string InputProblem { get; init; } = "Problem initialising Audio Input!";
    public string OutputError { get; init; } = "Audio Output Error";
    public string OutputProblem { get; init; } = "Problem Initialising Audio Output!";
    public string OwnVoiceProblem { get; init; } = "Problem Initialising Mic Audio Output!";
    public string AudioError { get; init; } = "Audio Error";
    public string AudioProblem { get; init; } = "Problem initialising Audio!";
    public string Microphone { get; init; } = "Microphone";
    public string Speakers { get; init; } = "Speakers";
    public string MicOutput { get; init; } = "Mic output";
    public string HasDisconnected { get; init; } = "SRS has disconnected from the server.";
    public string ChooseAnotherDevice { get; init; } = "Choose another device.";
    public string ChooseAnotherDeviceAndConnect { get; init; } = "Choose another device and connect again.";
    public string PostYourLog { get; init; } = "If the problem persists, please post your client log to the support Discord server.";
    public string DeviceNotAllowed { get; init; } =
        "Windows doesn't let SRS use it. Make sure to allow apps to access your microphone in the privacy settings.";
    public string DeviceGone { get; init; } = "It isn't connected any more.";
    public string DeviceFormat { get; init; } = "It doesn't support the sound format that SRS needs.";
    public string DeviceInUse { get; init; } = "Another program is using it, and doesn't share it.";
    public string NoAudioService { get; init; } = "The audio service of Windows isn't running.";
}