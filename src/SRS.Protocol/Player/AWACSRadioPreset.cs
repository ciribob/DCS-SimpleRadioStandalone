using System.Text.Json.Serialization;
namespace SRS.Protocol.Player;


using System;

//Pretty much identical to Radio.cs in the client - but i dont want to have to copy all the other DCS specific dependancies to common
//any changes to Radio.cs must also be here
public class AWACSRadioPreset
{
    [JsonPropertyName("channel")] public int channel = -1;

    [JsonPropertyName("enc")] public bool enc; // encryption enabled
    [JsonPropertyName("encKey")] public byte encKey;

    [JsonPropertyName("encMode")] public int encMode = 0;
    [JsonPropertyName("expansion")] public bool expansion;

    [JsonPropertyName("freq")] public double freq = 1;

    [JsonPropertyName("freqMax")] public double freqMax = 1;

    [JsonPropertyName("freqMin")] public double freqMin = 1;

    [JsonPropertyName("freqMode")] public int freqMode = 0;
    
    [JsonPropertyName("guardFreqMode")] public int guardFreqMode = 0;

    [JsonPropertyName("modulation")] public Modulation modulation = Modulation.DISABLED;

    [JsonPropertyName("name")] public string name = "";

    // Radio model (arc210, link16, r812, etc).
    [JsonPropertyName("model")] public string model = "";
    
    [JsonPropertyName("rtMode")] public int rtMode = 2;

    [JsonPropertyName("rxOnly")] public bool rxOnly;

    [JsonPropertyName("secFreq")] public double secFreq = 1;
    
    [JsonPropertyName("volMode")] public int volMode = 0;

    [JsonPropertyName("simul")] public bool simul;
}