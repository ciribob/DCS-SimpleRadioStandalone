using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Devices;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio;

/// <summary>The microphones and speakers this client uses.</summary>
public static class AudioDevices
{
    public static IAudioBackend Backend { get; } = new WasapiBackend();
}