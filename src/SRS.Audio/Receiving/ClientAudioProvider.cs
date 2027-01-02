using System;
using System.Numerics.Tensors;
using NAudio.Effects;
using NLog;
using SRS.Audio.Dsp;
using SRS.Audio.Mixing;
using SRS.Audio.RadioModels;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace SRS.Audio.Receiving;

/// <summary>
///     The voice of one sender. Its packets can come at any time and in any order; <see cref="Tick" /> hands out the sound
///     evenly, to every radio that receives it.
/// </summary>
internal sealed class ClientAudioProvider : IDisposable
{
    private const ulong AmbientOffsetHashDomain = 0xA0761D6478BD642FUL;

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly AmbientProvider _ambient;
    private readonly IClientAudioContext _context;
    private readonly VoiceJitterBuffer _jitter = new();

    // #FIXME: This should be one per emitter radio, not one per receiving radios.
    private readonly ClientTransmissionPipelineProvider[] _pipelines =
        new ClientTransmissionPipelineProvider[Constants.MAX_RADIOS];

    private readonly Random _random = new();
    private readonly Func<int, ITransmissionFrameSink> _receivers;
    private readonly AudioLevelTracker _voiceLevel = new(Constants.OUTPUT_SAMPLE_RATE, useVoiceActivity: true, minLevelDb: -90f);
    private StationModel _station;
    private IAudioEffect _voicePreMic;

    /// <param name="sender">Who it is.</param>
    /// <param name="receivers">Finds the radio with a number, or null.</param>
    public ClientAudioProvider(Guid sender, IClientAudioContext context, Func<int, ITransmissionFrameSink> receivers)
    {
        _context = context;
        // the top 53 bits are all that a double can hold
        _ambient = new AmbientProvider(context, (sender.DeterministicHash(AmbientOffsetHashDomain) >> 11) * (1d / (1UL << 53)));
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
        // so that it is ready when it is played
        _ = StationOf(audio.ClientGuid, audio.OriginalClientGuid, audio.Ambient).MeasureAmbientAsync(_context.Sounds.Effects);
        _jitter.AddSamples(audio with { Ambient = audio.Ambient?.Copy() });
    }

    private StationModel StationOf(Guid guid, Guid originalGuid, Ambient ambient)
    {
        var seat = _context.TryGetClient(guid != Guid.Empty ? guid : originalGuid, out var client) ? client.Seat : 0;
        return _context.Sounds.Stations.Get(ambient?.abType, seat);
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
        var station = StationOf(frame.Descriptor.Guid, frame.Descriptor.OriginalClientGuid, frame.Descriptor.Ambient);
        using var voice = new PooledArray<float>(frame.Voice.Length);
        ApplyMicrophone(station, frame.Voice.Span, voice.Span);
        _voiceLevel.Process(voice.Span);

        using var ambient = new PooledArray<float>(frame.Voice.Length);
        _ambient.Render(station, frame.Descriptor.Ambient, _voiceLevel.RmsLinear, ambient.Span);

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
                Fill(transmission.Audio.Span, receiver, receiver.NoAudioEffects ? frame.Voice.Span : voice.Span, ambient.Span);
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

    private void ApplyMicrophone(StationModel station, ReadOnlySpan<float> voice, Span<float> result)
    {
        if (!ReferenceEquals(_station, station))
        {
            _station = station;
            _voicePreMic = station.CreateVoicePreMicEffect();
        }

        voice.CopyTo(result);
        var ratio = Math.Clamp(_context.Effects.EffectsRatio, 0f, 1f);
        if (ratio >= 1f)
        {
            _voicePreMic.Process(result);
        }
        else if (ratio > 0f)
        {
            using var filtered = new PooledArray<float>(voice.Length);
            voice.CopyTo(filtered.Span);
            _voicePreMic.Process(filtered.Span);
            WetDryBlend.Blend(voice, filtered.Span, ratio, result);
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
        if (!receiver.NoAudioEffects && settings.AmbientCockpitNoise && receiver.Modulation != Modulation.MIDS &&
            (receiver.Modulation != Modulation.INTERCOM || settings.AmbientCockpitIntercomNoise))
            TensorPrimitives.Add(voice, ambient, audio);
        else
            voice.CopyTo(audio);
    }
}
