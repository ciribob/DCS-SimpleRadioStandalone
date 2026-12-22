namespace Ciribob.DCS.SimpleRadio.Standalone.Client.ViewModels;

/// <summary>A microphone or speakers to choose from.</summary>
/// <param name="Id">Null for no choice: the default device, or none for the own voice.</param>
/// <param name="Name">What the user sees.</param>
public sealed record SoundDevice(string Id, string Name)
{
    public override string ToString()
    {
        return Name;
    }
}

/// <summary>The ids of the chosen devices. Null for the default one, or none for the own voice.</summary>
public sealed record ChosenDevices(string Microphone, string Speakers, string OwnVoice);