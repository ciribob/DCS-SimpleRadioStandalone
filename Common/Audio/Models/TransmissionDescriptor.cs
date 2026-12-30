using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using System;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
public record class TransmissionDescriptor
{
    public ClientAudioReceiver[] Receivers { get; init; }
    public Guid Guid { get; init; }
    public Guid OriginalClientGuid { get; init; }
    public Ambient Ambient { get; init; }
    public string Unit { get; init; }
}
