using System;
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

    public Dictionary<Guid, ClientData> Clients { get; } = new();
    public RadioEffectOptions Effects { get; set; }
    public ReceivedVoiceOptions Voices { get; set; } = new();
    public RecordingOptions Recording { get; set; } = new();
    public RadioSounds Sounds { get; set; } = Shared;

    public bool TryGetClient(Guid guid, out ClientData client)
    {
        return Clients.TryGetValue(guid, out client);
    }

    public TunedRadio Tuned { get; set; } = new(251e6, Modulation.AM, false, "", false);
    public bool IsSending => Tuned.Sending;

    /// <summary>Who is heard now, and on guard.</summary>
    public (Guid Sender, bool OnGuard)? Heard { get; private set; }

    public TunedRadio Radio(int radio)
    {
        return Tuned;
    }

    public void Receiving(int radio, Guid sender, bool onGuard)
    {
        Heard = (sender, onGuard);
    }

    public void ReceivingEnded(int radio)
    {
        Heard = null;
    }
}
