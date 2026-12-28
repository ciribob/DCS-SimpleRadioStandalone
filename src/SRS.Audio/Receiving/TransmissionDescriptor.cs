using System;
using SRS.Protocol.Player;

namespace SRS.Audio.Receiving;

internal sealed record class TransmissionDescriptor
{
    public ClientAudioReceiver[] Receivers { get; init; }
    public string Guid { get; init; }
    public string OriginalClientGuid { get; init; }
    public Ambient Ambient { get; init; }
}
