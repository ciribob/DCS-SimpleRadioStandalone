using System.Collections.Generic;
using SRS.Audio;
using SRS.Protocol.Player;

namespace SRS.Tests.Support;

internal sealed class TestAudioContext : IClientAudioContext
{
    private static readonly RadioSounds Shared = new(); // they take a while to load

    public TestAudioContext(RadioEffectOptions effects = null)
    {
        Effects = effects ?? new RadioEffectOptions();
    }

    public Dictionary<string, ClientData> Clients { get; } = new();
    public RadioEffectOptions Effects { get; set; }
    public ReceivedVoiceOptions Voices { get; set; } = new();
    public RecordingOptions Recording { get; set; } = new();
    public RadioSounds Sounds => Shared;

    public bool TryGetClient(string guid, out ClientData client)
    {
        return Clients.TryGetValue(guid, out client);
    }
}
