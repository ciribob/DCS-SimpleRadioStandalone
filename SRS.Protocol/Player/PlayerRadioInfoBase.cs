using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace SRS.Protocol.Player;

public class PlayerRadioInfoBase
{
    [JsonPropertyName("ambient")] public Ambient ambient = new()
    {
        vol = 0.0f,
        abType = ""
    };

    [JsonPropertyName("iff")] public Transponder iff = new();

    [JsonPropertyName("radios")] public RadioBase[] radios = new RadioBase[Constants.MAX_RADIOS]; //10 + intercom

    [JsonPropertyName("unit")] public string unit = "";

    [JsonPropertyName("unitId")] public uint unitId;


    public PlayerRadioInfoBase()
    {
        for (var i = 0; i < radios.Length; i++) radios[i] = new RadioBase();
    }

    [JsonIgnore] public long LastUpdate { get; set; }


    public void Reset()
    {
        ambient = new Ambient
        {
            vol = 1.0f,
            abType = ""
        };
        unit = "";
        for (var i = 0; i < radios.Length; i++) radios[i] = new RadioBase();
    }

    // override object.Equals
    public override bool Equals(object compare)
    {
        try
        {
            if (compare == null || GetType() != compare.GetType()) return false;

            var compareRadio = compare as PlayerRadioInfoBase;

            if (!unit.Equals(compareRadio.unit)) return false;

            if (unitId != compareRadio.unitId) return false;

            if (iff == null || compareRadio.iff == null) return false;

            //check iff
            if (!iff.Equals(compareRadio.iff)) return false;

            if (ambient == null || compareRadio.ambient == null) return false;

            //check ambient
            if (!ambient.Equals(compareRadio.ambient)) return false;

            for (var i = 0; i < radios.Length; i++)
            {
                var radio1 = radios[i];
                var radio2 = compareRadio.radios[i];

                if (radio1 != null && radio2 != null)
                    if (!radio1.Equals(radio2))
                        return false;
            }
        }
        catch
        {
            return false;
        }


        return true;
    }

    public override int GetHashCode() => HashCode.Combine(unit, unitId, iff, ambient, radios);


    public PlayerRadioInfoBase DeepClone()
    {
        var clone = (PlayerRadioInfoBase)MemberwiseClone();

        clone.iff = iff?.Copy();
        clone.ambient = ambient?.Copy();
        //ignore position

        clone.radios = new RadioBase[Constants.MAX_RADIOS];

        for (var i = 0; i < clone.radios.Length; i++) clone.radios[i] = radios[i].DeepClone();

        return clone;
    }

    /// <summary>The first radio that receives it, or else the last one that receives only noise. Null without either.</summary>
    public RadioBase CanHearTransmission(double frequency,
        Modulation modulation,
        byte encryptionKey,
        bool strictEncryption,
        uint sendingUnitId,
        List<int> blockedRadios,
        out RadioReceivingState receivingState,
        out bool decryptable)
    {
        var signal = new Signal(frequency, modulation, encryptionKey, sendingUnitId);
        var on = -1;
        Reception best = default;

        for (var i = 0; i < radios.Length; i++)
        {
            if (radios[i] == null || Reception.Of(signal, radios[i].GetTuning(), unitId, blockedRadios.Contains(i),
                    strictEncryption) is not { } reception) continue;

            on = i;
            best = reception;
            if (reception.Usable) break;
        }

        decryptable = best.Decryptable;
        receivingState = on < 0 ? null : RadioReceivingState.Now(on, best.OnGuard);
        return on < 0 ? null : radios[on];
    }
}
