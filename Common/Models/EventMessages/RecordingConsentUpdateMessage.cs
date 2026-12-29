namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Models.EventMessages;

public class RecordingConsentUpdateMessage
{
    public bool? AllowRecord { get; init; }
    public bool? AllowIntercomRecord { get; init; }
}
