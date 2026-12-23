using SRS.Audio.Devices;
using SRS.Audio.Devices.Wasapi;

namespace SRS.Client.WPF.Audio;

/// <summary>The microphones and speakers this client uses.</summary>
public static class AudioDevices
{
    public static IAudioBackend Backend { get; } = new WasapiBackend();
}