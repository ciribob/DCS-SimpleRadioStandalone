namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;

public class AllowRecordingChangedMessage
{
    public bool AllowRecording { get; }

    public AllowRecordingChangedMessage(bool allowRecording)
    {
        AllowRecording = allowRecording;
    }
}
