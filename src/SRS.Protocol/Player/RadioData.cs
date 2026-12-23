using System;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SRS.Protocol.Player;

public partial class RadioData
{
    private string _name = "";
    [JsonPropertyName("enc")] public bool enc; // encryption enabled
    [JsonPropertyName("encKey")] public byte encKey;
    [JsonPropertyName("freq")] public double freq = 1;
    [JsonPropertyName("modulation")] public Modulation modulation = Modulation.DISABLED;

    //should the radio restransmit?
    [JsonPropertyName("retransmit")] public bool retransmit = false;
    [JsonPropertyName("secFreq")] public double secFreq = 1;

    //override for intercom - to allow tuning to another units intercom for instructor mode
    [JsonPropertyName("IntercomUnitId")] public uint IntercomUnitId { get; set; } = 0;

    private string _model = "";

    // Radio model, lowercase alphanumeric only (arc123, r456, etc).
    [JsonPropertyName("Model")] public string Model
    {
        get => _model;
        set { 
            value ??= "";

            value = value.ToLowerInvariant().Trim();

            value = NormaliseRadioRegex().Replace(value, "");
            if (value.Length > 32)
            {
                value = value.Substring(0, 32);
            }
            _model = value;
        }
    }

    [JsonPropertyName("Name")] public string Name
    {
        get => _name;
        set
        {
            value ??= "";

            value = value.ToLowerInvariant().Trim();

            value = NormaliseRadioRegex().Replace(value, "");
            
            if (value.Length > 32)
            {
                value = value.Substring(0, 32);
            }
            _name = value;
        }
    }


    /**
     * Used to determine if we should send an update to the server or not
     * We only need to do that if something that would stop us Receiving happens which
     * is frequencies and modulation
     */
    public override bool Equals(object? obj)
    {
        if (obj == null || GetType() != obj.GetType())
            return false;

        var compare = (RadioData)obj;

        if (!FreqCloseEnough(freq, compare.freq)) return false;
        if (modulation != compare.modulation) return false;
        if (enc != compare.enc) return false;
        if (encKey != compare.encKey) return false;
        if (retransmit != compare.retransmit) return false;
        if (!FreqCloseEnough(secFreq, compare.secFreq)) return false;
        if (Model != compare?.Model) return false;
        if (IntercomUnitId != compare.IntercomUnitId) return false;

        return true;
    }

    public override int GetHashCode() => HashCode.Combine(freq, modulation, enc, encKey, retransmit, secFreq, Name, IntercomUnitId);

    //comparing doubles is risky - check that we're close enough to hear (within 500 Hz)

    public static bool FreqCloseEnough(double freq1, double freq2)
    {
        var diff = Math.Abs(freq1 - freq2);

        return diff < 500;
    }

    public Tuning GetTuning()
    {
        return new Tuning(freq, secFreq, modulation, enc ? encKey : (byte)0, IntercomUnitId);
    }

    public RadioData DeepClone()
    {
        return new RadioData
        {
            enc = enc,
            modulation = modulation,
            secFreq = secFreq,
            encKey = encKey,
            freq = freq,
            Model = Model,
            IntercomUnitId = IntercomUnitId
        };
    }


    [GeneratedRegex("[^a-zA-Z0-9]")]
    private static partial Regex NormaliseRadioRegex();
}