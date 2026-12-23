using System;
using System.Text.Json.Serialization;
using SRS.Protocol.Json;
using SRS.Protocol.Player;

namespace SRS.Radios.State;

public class Radio
{
    public enum EncryptionMode
    {
        NO_ENCRYPTION = 0,
        ENCRYPTION_JUST_OVERLAY = 1,
        ENCRYPTION_FULL = 2,
        ENCRYPTION_COCKPIT_TOGGLE_OVERLAY_CODE = 3

        // 0  is no controls
        // 1 is FC3 Gui Toggle + Gui Enc key setting
        // 2 is InCockpit toggle + Incockpit Enc setting
        // 3 is Incockpit toggle + Gui Enc Key setting
    }

    public enum FreqMode
    {
        COCKPIT = 0,
        OVERLAY = 1
    }

    public enum RetransmitMode
    {
        COCKPIT = 0,
        OVERLAY = 1,
        DISABLED = 2
    }

    public enum VolumeMode
    {
        COCKPIT = 0,
        OVERLAY = 1
    }

    [JsonNetworkIgnoreSerialization] [JsonPropertyName("channel")] public int channel = -1;

    [JsonPropertyName("enc")] public bool enc; // encryption enabled
    [JsonPropertyName("encKey")] public byte encKey;


    [JsonNetworkIgnoreSerialization] [JsonPropertyName("encMode")] public EncryptionMode encMode = EncryptionMode.NO_ENCRYPTION;

    [JsonPropertyName("expansion")] public bool expansion;

    [JsonPropertyName("freq")] public double freq = 1;

    [JsonNetworkIgnoreSerialization] [JsonPropertyName("freqMax")] public double freqMax = 1;

    [JsonNetworkIgnoreSerialization] [JsonPropertyName("freqMin")] public double freqMin = 1;

    [JsonPropertyName("freqMode")] public FreqMode freqMode = FreqMode.COCKPIT;

    [JsonPropertyName("guardFreqMode")] public FreqMode guardFreqMode = FreqMode.COCKPIT;

    [JsonPropertyName("modulation")] public Modulation modulation = Modulation.DISABLED;

    [JsonNetworkIgnoreSerialization] [JsonPropertyName("name")] public string name = "";

    // Radio model (arc210, link16, r812, etc).
    [JsonNetworkIgnoreSerialization] [JsonPropertyName("model")] public string model = "";

    //should the radio restransmit?
    [JsonPropertyName("retransmit")] public bool retransmit;

    [JsonNetworkIgnoreSerialization]
    //override for intercom - to allow tuning to another units intercom for instructor mode
    [JsonPropertyName("IntercomUnitId")] public uint IntercomUnitId { get; set; } = 0;

    [JsonPropertyName("rtMode")] public RetransmitMode rtMode = RetransmitMode.DISABLED;

    [JsonNetworkIgnoreSerialization] [JsonPropertyName("rxOnly")] public bool rxOnly;

    [JsonPropertyName("secFreq")] public double secFreq = 1;

    [JsonNetworkIgnoreSerialization] [JsonPropertyName("simul")] public bool simul;

    [JsonPropertyName("volMode")] public VolumeMode volMode = VolumeMode.COCKPIT;

    [JsonNetworkIgnoreSerialization] [JsonPropertyName("volume")] public float volume = 1.0f;

    /**
     * Used to determine if we should send an update to the server or not
     * We only need to do that if something that would stop us Receiving happens which
     * is frequencies and modulation
     */
    public override bool Equals(object obj)
    {
        if (obj == null || GetType() != obj.GetType())
            return false;

        var compare = (Radio)obj;

        if (!name.Equals(compare.name)) return false;
        if (!model.Equals(compare.model)) return false;
        if (!RadioBase.FreqCloseEnough(freq, compare.freq)) return false;
        if (modulation != compare.modulation) return false;
        if (enc != compare.enc) return false;
        if (encKey != compare.encKey) return false;
        if (retransmit != compare.retransmit) return false;
        if (!RadioBase.FreqCloseEnough(secFreq, compare.secFreq)) return false;
        if (IntercomUnitId != compare.IntercomUnitId) return false;
        //if (volume != compare.volume)
        //{
        //    return false;
        //}
        //if (freqMin != compare.freqMin)
        //{
        //    return false;
        //}
        //if (freqMax != compare.freqMax)
        //{
        //    return false;
        //}


        return true;
    }

    public override int GetHashCode() =>
        HashCode.Combine(name, freq, modulation, enc, encKey, retransmit, secFreq, IntercomUnitId);

    public Tuning GetTuning()
    {
        return new Tuning(freq, secFreq, modulation, enc ? encKey : (byte)0, IntercomUnitId);
    }

    public Radio DeepClone()
    {
        //probably can use memberswise clone
        return new Radio
        {
            channel = channel,
            enc = enc,
            encKey = encKey,
            encMode = encMode,
            expansion = expansion,
            freq = freq,
            freqMax = freqMax,
            freqMin = freqMin,
            freqMode = freqMode,
            guardFreqMode = guardFreqMode,
            modulation = modulation,
            secFreq = secFreq,
            name = name,
            model = model,
            simul = simul,
            volMode = volMode,
            volume = volume,
            retransmit = retransmit,
            rtMode = rtMode,
            rxOnly = rxOnly,
            IntercomUnitId = IntercomUnitId
        };
    }
}
