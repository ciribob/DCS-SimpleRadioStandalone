using System;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using SRS.Protocol;
using SRS.Protocol.Player;
using SRS.Radios.State;

namespace SRS.Adapters.DCS;

/// <summary>One radio, as the DCS export script and flight panel programs know it.</summary>
internal sealed class DCSRadio
{
    [JsonPropertyName("IntercomUnitId")] public uint IntercomUnitId { get; set; }

    [JsonPropertyName("channel")] public int Channel { get; set; } = -1;

    [JsonPropertyName("enc")] public bool Enc { get; set; }

    [JsonPropertyName("encKey")] public byte EncKey { get; set; }

    [JsonPropertyName("encMode")] public Radio.EncryptionMode EncMode { get; set; }

    [JsonPropertyName("expansion")] public bool Expansion { get; set; }

    [JsonPropertyName("freq")] public double Freq { get; set; } = 1;

    [JsonPropertyName("freqMax")] public double FreqMax { get; set; } = 1;

    [JsonPropertyName("freqMin")] public double FreqMin { get; set; } = 1;

    [JsonPropertyName("freqMode")] public Radio.FreqMode FreqMode { get; set; }

    [JsonPropertyName("guardFreqMode")] public Radio.FreqMode GuardFreqMode { get; set; }

    [JsonPropertyName("modulation")] public Modulation Modulation { get; set; } = Modulation.DISABLED;

    [JsonPropertyName("name")] public string Name { get; set; } = "";

    [JsonPropertyName("model")] public string Model { get; set; } = "";

    [JsonPropertyName("retransmit")] public bool Retransmit { get; set; }

    [JsonPropertyName("rtMode")] public Radio.RetransmitMode RtMode { get; set; } = Radio.RetransmitMode.DISABLED;

    [JsonPropertyName("rxOnly")] public bool RxOnly { get; set; }

    [JsonPropertyName("secFreq")] public double SecFreq { get; set; } = 1;

    [JsonPropertyName("simul")] public bool Simul { get; set; }

    [JsonPropertyName("volMode")] public Radio.VolumeMode VolMode { get; set; }

    [JsonPropertyName("volume")] public float Volume { get; set; } = 1.0f;

    // what happens on it right now: only sent, never read
    [JsonPropertyName("IsReceiving")] public bool IsReceiving { get; private set; }
    [JsonPropertyName("ReceivedFrom")] public Guid ReceivedFrom { get; private set; }

    // on guard
    [JsonPropertyName("IsReceivingSecondary")] public bool IsReceivingSecondary { get; private set; }
    [JsonPropertyName("ReceivedSecondaryFrom")] public Guid ReceivedSecondaryFrom { get; private set; }
    [JsonPropertyName("IsSending")] public bool IsSending { get; private set; }

    public void Show(RadioReceivingState? receiving, bool sending)
    {
        IsSending = sending;
        if (receiving is not { IsReceiving: true }) return;

        var sender = receiving.Sender;
        (IsReceiving, ReceivedFrom) = receiving.IsSecondary ? (false, Guid.Empty) : (true, sender);
        (IsReceivingSecondary, ReceivedSecondaryFrom) = receiving.IsSecondary ? (true, sender) : (false, Guid.Empty);
    }

    [return: NotNullIfNotNull(nameof(radio))]
    public static DCSRadio? From(Radio? radio)
    {
        return radio == null ? null : new DCSRadio
        {
            IntercomUnitId = radio.IntercomUnitId,
            Channel = radio.channel,
            Enc = radio.enc,
            EncKey = radio.encKey,
            EncMode = radio.encMode,
            Expansion = radio.expansion,
            Freq = radio.freq,
            FreqMax = radio.freqMax,
            FreqMin = radio.freqMin,
            FreqMode = radio.freqMode,
            GuardFreqMode = radio.guardFreqMode,
            Modulation = radio.modulation,
            Name = radio.name,
            Model = radio.model,
            Retransmit = radio.retransmit,
            RtMode = radio.rtMode,
            RxOnly = radio.rxOnly,
            SecFreq = radio.secFreq,
            Simul = radio.simul,
            VolMode = radio.volMode,
            Volume = radio.volume
        };
    }

    public Radio ToRadio()
    {
        return new Radio
        {
            IntercomUnitId = IntercomUnitId,
            channel = Channel,
            enc = Enc,
            encKey = EncKey,
            encMode = EncMode,
            expansion = Expansion,
            freq = Freq,
            freqMax = FreqMax,
            freqMin = FreqMin,
            freqMode = FreqMode,
            guardFreqMode = GuardFreqMode,
            modulation = Modulation,
            name = Name,
            model = Model,
            retransmit = Retransmit,
            rtMode = RtMode,
            rxOnly = RxOnly,
            secFreq = SecFreq,
            simul = Simul,
            volMode = VolMode,
            volume = Volume
        };
    }
}
