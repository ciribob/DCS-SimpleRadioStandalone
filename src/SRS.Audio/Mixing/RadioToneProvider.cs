using System;
using System.Runtime.InteropServices;
using NAudio.Wave;
using SRS.Audio.Effects;
using SRS.Protocol.Player;

namespace SRS.Audio.Mixing;

/// <summary>The tones of one radio, at the start and the end of what it receives and sends.</summary>
internal sealed class RadioToneProvider(IClientAudioContext context, int radio)
{
    private readonly AudioEffectLibrary _effects = context.Sounds.Effects;

    // apart, so that a call that comes in doesn't cut off the tone of the player's own
    private readonly BufferedWaveProvider _received = NewBuffer();
    private readonly BufferedWaveProvider _sent = NewBuffer();

    private Modulation _modulation;
    private bool _receiving;

    public void ReceivingStarted(bool encrypted, Modulation modulation)
    {
        if (_receiving) return;
        _receiving = true;
        _modulation = modulation;
        // a call that comes right after another one cuts its end tone short
        _received.ClearBuffer();

        // MIDS has none, not even on the intercom
        var settings = context.Effects;
        if (settings.RadioRxStartEffect && !(modulation == Modulation.MIDS && settings.MidsRadioEffect))
            Play(_received, StartTone(encrypted, _effects.KY58EncryptionEndTone));
    }

    /// <returns>Whether it ends now, so that there can be a tone.</returns>
    public bool ReceivingEnded()
    {
        if (!_receiving) return false;
        _receiving = false;
        if (context.Effects.RadioRxEndEffect) Play(_received, EndTone(_modulation));
        return true;
    }

    public void TransmissionStarted(bool encrypted, Modulation modulation)
    {
        var settings = context.Effects;
        if (!settings.RadioTxStartEffect) return;

        var mids = modulation == Modulation.MIDS && settings.MidsRadioEffect && radio != 0 &&
                   !(encrypted && settings.RadioEncryptionEffects);
        Play(_sent, mids ? _effects.MIDSTransmitTone : StartTone(encrypted, _effects.KY58EncryptionTransmitTone));
    }

    public void TransmissionEnded(Modulation modulation)
    {
        if (context.Effects.RadioTxEndEffect) Play(_sent, EndTone(modulation));
    }

    public int ReadReceived(Span<float> buffer)
    {
        return _received.Read(MemoryMarshal.AsBytes(buffer)) / sizeof(float);
    }

    public int ReadSent(Span<float> buffer)
    {
        return _sent.Read(MemoryMarshal.AsBytes(buffer)) / sizeof(float);
    }

    public void Clear()
    {
        _received.ClearBuffer();
        _sent.ClearBuffer();
    }

    private CachedAudioEffect StartTone(bool encrypted, CachedAudioEffect encryptionTone)
    {
        var settings = context.Effects;
        if (radio == 0) return _effects.IntercomStart(settings.IntercomStartSound);

        return encrypted && settings.RadioEncryptionEffects
            ? encryptionTone
            : _effects.RadioStart(settings.RadioStartSound);
    }

    private CachedAudioEffect EndTone(Modulation modulation)
    {
        var settings = context.Effects;
        if (radio == 0) return _effects.IntercomEnd(settings.IntercomEndSound);

        return modulation == Modulation.MIDS && settings.MidsRadioEffect
            ? _effects.MIDSEndTone
            : _effects.RadioEnd(settings.RadioEndSound);
    }

    private static void Play(BufferedWaveProvider buffer, CachedAudioEffect tone)
    {
        if (tone is { Loaded: true }) buffer.AddSamples(MemoryMarshal.AsBytes<float>(tone.AudioEffectFloat));
    }

    private static BufferedWaveProvider NewBuffer()
    {
        return new BufferedWaveProvider(AudioTime.OutputFormat, TimeSpan.FromSeconds(5))
            { DiscardOnBufferOverflow = true, ReadFully = false };
    }
}
