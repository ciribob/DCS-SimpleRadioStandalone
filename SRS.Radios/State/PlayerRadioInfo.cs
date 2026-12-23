using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace SRS.Radios.State;

public class PlayerRadioInfo
{
    //HOTAS or IN COCKPIT controls
    public enum RadioSwitchControls
    {
        HOTAS = 0,
        IN_COCKPIT = 1
    }

    public enum SimultaneousTransmissionControl
    {
        ENABLED_INTERNAL_SRS_CONTROLS = 1,
        EXTERNAL_DCS_CONTROL = 0
    }

    [JsonIgnore] public static readonly uint
        UnitIdOffset = 100000000; // this is where non aircraft "Unit" Ids start from for satcom intercom

    [JsonPropertyName("ambient")] public Ambient ambient = new()
    {
        vol = 0.0f,
        abType = ""
    };

    [JsonPropertyName("capabilities")] public AircraftCapabilities capabilities = new();

    [JsonPropertyName("control")] public RadioSwitchControls control = RadioSwitchControls.HOTAS;

    [JsonPropertyName("iff")] public Transponder iff = new();

    [JsonPropertyName("inAircraft")] public bool inAircraft = false;

    [JsonPropertyName("intercomHotMic")] public bool intercomHotMic = false; //if true switch to intercom and transmit

    [JsonPropertyName("latLng")] public LatLngPosition latLng = new();

    [JsonPropertyName("name")] public string name = "";

    [JsonPropertyName("ptt")] public volatile bool ptt;

    [JsonPropertyName("radios")] public Radio[] radios = new Radio[Constants.MAX_RADIOS]; //10 + intercom

    [JsonPropertyName("seat")] public int seat;

    [JsonPropertyName("selected")] public short selected;

    [JsonPropertyName("simultaneousTransmission")] public bool simultaneousTransmission; // Global toggle enabling simultaneous transmission on multiple radios, activated via the AWACS panel

    [JsonPropertyName("simultaneousTransmissionControl")] public SimultaneousTransmissionControl simultaneousTransmissionControl =
        SimultaneousTransmissionControl.EXTERNAL_DCS_CONTROL;

    [JsonPropertyName("unit")] public string unit = "";

    [JsonPropertyName("unitId")] public uint unitId;

    public PlayerRadioInfo()
    {
        for (var i = 0; i < Constants.MAX_RADIOS; i++) radios[i] = new Radio();
    }

    [JsonIgnore] public long LastUpdate { get; set; }

    public void Reset()
    {
        name = "";
        latLng = new LatLngPosition();
        ambient = new Ambient
        {
            vol = 1.0f,
            //  pitch = 1.0f,
            abType = ""
        };
        ptt = false;
        selected = 0;
        unit = "";
        unitId = 0; // the same aircraft counts as a new one, or its radios would keep the frequencies of no radio
        simultaneousTransmission = false;
        simultaneousTransmissionControl = SimultaneousTransmissionControl.EXTERNAL_DCS_CONTROL;
        LastUpdate = 0;
        seat = 0;
        for (var i = 0; i < Constants.MAX_RADIOS; i++) radios[i] = new Radio();
    }

    // override object.Equals
    public override bool Equals(object compare)
    {
        try
        {
            if (compare == null || GetType() != compare.GetType()) return false;

            var compareRadio = compare as PlayerRadioInfo;

            if (control != compareRadio.control) return false;
            //if (side != compareRadio.side)
            //{
            //    return false;
            //}
            if (!name.Equals(compareRadio.name)) return false;
            if (!unit.Equals(compareRadio.unit)) return false;

            if (unitId != compareRadio.unitId) return false;

            if (inAircraft != compareRadio.inAircraft) return false;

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

    public override int GetHashCode() =>
        HashCode.Combine(control, name, unit, unitId, inAircraft, iff, ambient, radios);


    /*
     * Was Radio updated in the last 10 Seconds
     */

    public bool IsCurrent()
    {
        return LastUpdate > MonotonicClock.Ticks - 100000000;
    }

    public PlayerRadioInfo DeepClone()
    {
        var clone = (PlayerRadioInfo)MemberwiseClone();

        clone.iff = iff.Copy();
        clone.ambient = ambient.Copy();
        //ignore position
        clone.radios = new Radio[Constants.MAX_RADIOS];

        for (var i = 0; i < radios.Length; i++) clone.radios[i] = radios[i].DeepClone();

        return clone;
    }

    public PlayerRadioInfoBase ConvertToRadioBase()
    {
        var radiosBase = new RadioBase[Constants.MAX_RADIOS];
        for (var i = 0; i < radiosBase.Length; i++)
        {
            var radio = radios[i];
            radiosBase[i] = new RadioBase
            {
                enc = radio.enc,
                encKey = radio.encKey,
                freq = radio.freq,
                modulation = radio.modulation,
                retransmit = radio.retransmit,
                secFreq = radio.secFreq,
                Model = radio.model,
                IntercomUnitId = radio.IntercomUnitId
            };
        }

        return new PlayerRadioInfoBase
        {
            ambient = ambient?.Copy(),
            iff = iff?.Copy(),
            unit = unit,
            unitId = unitId,
            radios = radiosBase
        };
    }


    /// <summary>
    ///     The radio that plays it: preferably the selected one, then an audible one, then the lowest numbered. If none
    ///     can, the last one that receives only noise. Null without either.
    /// </summary>
    public Radio CanHearTransmission(double frequency,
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
        var bestScore = -1;
        Reception best = default;

        for (var i = 0; i < radios.Length; i++)
        {
            if (radios[i] == null || Reception.Of(signal, radios[i].GetTuning(), unitId, blockedRadios.Contains(i),
                    strictEncryption) is not { } reception) continue;

            var score = reception.Usable ? (i == selected ? 2 : 0) + (radios[i].volume > 0 ? 1 : 0) : -1;
            if (score < bestScore || (score == bestScore && reception.Usable)) continue;

            on = i;
            best = reception;
            bestScore = score;
        }

        decryptable = best.Decryptable;
        receivingState = on < 0 ? null : RadioReceivingState.Now(on, best.OnGuard);
        return on < 0 ? null : radios[on];
    }
}
