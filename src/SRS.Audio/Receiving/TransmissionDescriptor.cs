using System;
using SRS.Protocol.Player;

namespace SRS.Audio.Receiving;

internal sealed record class TransmissionDescriptor
{
    public ClientAudioReceiver[] Receivers { get; init; }
    public Guid Guid { get; init; }
    public Guid OriginalClientGuid { get; init; }
    public Ambient Ambient { get; init; }
}
