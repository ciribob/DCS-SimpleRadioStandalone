using System;
using System.Collections.Generic;
using System.Numerics.Tensors;
using NLog;
using SRS.Audio.Dsp;
using SRS.Audio.Effects;
using SRS.Audio.Mixing;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace SRS.Audio.Receiving;

/// <summary>
///     The voice of one sender. Its packets can come at any time and in any order; <see cref="Tick" /> hands out the sound
///     evenly, to every radio that receives it.
/// </summary>
internal sealed class ClientAudioProvider : IDisposable
{
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly Dictionary<string, int> _ambientProgress = new();
    private readonly IClientAudioContext _context;
    private readonly VoiceJitterBuffer _jitter = new();

    // #FIXME: This should be one per emitter radio, not one per receiving radios.
    private readonly ClientTransmissionPipelineProvider[] _pipelines =
        new ClientTransmissionPipelineProvider[Constants.MAX_RADIOS];

    private readonly Random _random = new();
    private readonly Func<int, ITransmissionFrameSink> _receivers;

    /// <param name="receivers">Finds the radio with a number, or null.</param>
    public ClientAudioProvider(IClientAudioContext context, Func<int, ITransmissionFrameSink> receivers)
    {
        _context = context;
        _receivers = receivers;
    }

    /// <summary>When its last packet came, as <see cref="MonotonicClock" /> ticks.</summary>
    internal long LastHeard { get; set; }

    public void Dispose()
    {
        _jitter.Dispose();
    }

    /// <summary>From any thread.</summary>
    public void AddClientAudioSamples(ClientAudio audio)
    {
        _jitter.AddSamples(audio with { Ambient = audio.Ambient?.Copy() });
    }

    /// <summary>Forgets what hasn't been played.</summary>
    public void Clear()
    {
        _jitter.Clear();
    }

    /// <summary>Passes on the next stretch of sound, if there is any. Always from the same thread.</summary>
    public void Tick(TimeSpan duration)
    {
        using var frame = _jitter.Read(duration);
        // most of the time nobody talks
        if (frame.Voice.Length == 0) return;

        // what the microphone of the sender picked up, the same for all radios
        using var ambient = new PooledArray<float>(frame.Voice.Length);
        ambient.Span.Clear();
        AddCockpitAmbientAudio(frame.Descriptor.Ambient, ambient.Span);

        foreach (var receiver in frame.Descriptor.Receivers)
        {
            var id = receiver.ReceivedRadio;
            if (id < 0 || id >= _pipelines.Length || _receivers(id) is not { } radio) continue;

            var transmission = new TransmissionFrame
            {
                Guid = frame.Descriptor.Guid,
                OriginalClientGuid = frame.Descriptor.OriginalClientGuid,
                Receiver = receiver,
                Audio = new PooledArray<float>(frame.Voice.Length) // the transmission owns it
            };
            try
            {
                Fill(transmission.Audio.Span, receiver, frame.Voice.Span, ambient.Span);
                _pipelines[id] ??= new ClientTransmissionPipelineProvider(_context);
                _pipelines[id].Process(transmission);
                radio.AddTransmissionFrame(transmission);
            }
            catch (Exception e)
            {
                Logger.Warn(e, $"Processing failure on {id}");
                transmission.Dispose();
            }
        }
    }

    private void Fill(Span<float> audio, ClientAudioReceiver receiver, ReadOnlySpan<float> voice,
        ReadOnlySpan<float> ambient)
    {
        if (!receiver.Decryptable)
        {
            // noise at an eighth of the maximum volume
            foreach (ref var sample in audio) sample = _random.Next(-32768 / 8, 32768 / 8) / 32768f;
            return;
        }

        // not on the intercom unless the player wants that, and never with MIDS
        var settings = _context.Effects;
        if (settings.AmbientCockpitNoise && receiver.Modulation != Modulation.MIDS &&
            (receiver.Modulation != Modulation.INTERCOM || settings.AmbientCockpitIntercomNoise))
            TensorPrimitives.Add(voice, ambient, audio);
        else
            voice.CopyTo(audio);
    }

    private void AddCockpitAmbientAudio(Ambient ambient, Span<float> audio)
    {
        if (string.IsNullOrEmpty(ambient?.abType)) return;

        var effect = _context.Sounds.Effects.GetAmbientEffect(ambient.abType);
        if (effect is not { Loaded: true, AudioEffectFloat.Length: > 0 }) return;

        var volume = (float)Decibels.DecibelsToLinear(Decibels.GetTargetdB(effect.RMS, ambient.vol)) *
                     Decibels.ConvertRadioVolumeSlider(_context.Effects.AmbientCockpitNoiseVolume, true);
        _ambientProgress[ambient.abType] = VoiceMath.MixLoop(audio, effect.AudioEffectFloat, volume,
            _ambientProgress.GetValueOrDefault(ambient.abType, 0));
    }
}
