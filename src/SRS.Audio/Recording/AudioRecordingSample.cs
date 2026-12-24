using System.Collections.Generic;
using SRS.Audio.Receiving;

namespace SRS.Audio.Recording;

//this holds all transmissions received in a single tick ready for processing on another thread to ensure we dont slow the other
//processing loop
internal class AudioRecordingSample
{
    public int RadioId { get; set; }
    public List<DeJitteredTransmission> MainRadioClientTransmissions { get; set; }
    public List<DeJitteredTransmission> SecondaryRadioClientTransmissions { get; set; }
}