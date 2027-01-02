namespace SRS.Protocol;

public class Constants
{
    public static readonly int MIC_SAMPLE_RATE = 16000;
    public static readonly int MIC_INPUT_AUDIO_LENGTH_MS = 40;
    public static readonly int MIC_SEGMENT_FRAMES = MIC_SAMPLE_RATE / 1000 * MIC_INPUT_AUDIO_LENGTH_MS;
    public static readonly int OUTPUT_SAMPLE_RATE = 48000;
    public static readonly int OUTPUT_AUDIO_LENGTH_MS = 40;
    public static readonly int OUTPUT_SEGMENT_FRAMES = OUTPUT_SAMPLE_RATE / 1000 * OUTPUT_AUDIO_LENGTH_MS;
    public static readonly int JITTER_BUFFER = 50; //in milliseconds
    public static readonly int MAX_RADIOS = 11;

    /// <summary>How strong a signal is while the server doesn't care about distance.</summary>
    public const double DEFAULT_RECEIVED_POWER_DBM = -60;

    //no updates will be sent if there are no changes for this number of seconds
    public static readonly int CLIENT_UPDATE_INTERVAL_LIMIT = 180;
}