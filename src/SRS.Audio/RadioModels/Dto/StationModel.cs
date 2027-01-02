using System.Collections.Generic;

namespace SRS.Audio.RadioModels.Dto;

internal class StationProfile
{
    public string Ambient { get; set; } = "";
    public float? AmbientReferenceDb { get; set; }
    public IEffect VoicePreMic { get; set; }
    public IEffect AmbientPreMic { get; set; }
}

internal sealed class StationModel : StationProfile
{
    public int Version { get; set; } = 1;
    public Dictionary<string, StationProfile> Seats { get; set; } = new();
}
