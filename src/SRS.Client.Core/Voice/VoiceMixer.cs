using System;
using System.Collections.Concurrent;
using System.Linq;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using NLog;
using SRS.Audio;
using SRS.Audio.Mixing;
using SRS.Audio.Receiving;
using SRS.Audio.Recording;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace SRS.Client.Core.Voice;

/// <summary>Everything the player hears: all senders on all radios, with their effects and tones.</summary>
public sealed class VoiceMixer : IVoiceOutput
{
    private const int MaxSenders = 500;
    private readonly IClientAudioContext _context;
    private readonly MixingSampleProvider _mix;
    private readonly RadioMixingProvider[] _radios = new RadioMixingProvider[Constants.MAX_RADIOS];
    private readonly PanningSampleProvider[] _panned = new PanningSampleProvider[Constants.MAX_RADIOS];
    private readonly ConcurrentDictionary<string, ClientAudioProvider> _senders = new();
    private readonly VolumeSampleProviderWithPeak _volume;

    internal VoiceMixer(IClientAudioContext context, AudioRecordingManager recording)
    {
        _context = context;
        var format = WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 2);
        _mix = new MixingSampleProvider(format) { ReadFully = true };
        for (var i = 0; i < _radios.Length; i++)
        {
            _radios[i] = new RadioMixingProvider(i, context, recording);
            _panned[i] = new PanningSampleProvider(_radios[i]);
            _mix.AddMixerInput(_panned[i]);
        }

        _volume = new VolumeSampleProviderWithPeak(new Ticking(_mix, Tick),
            peak => Level = (float)Decibels.ConvertFloatToDB(peak));
        Output = new CurrentSound(_volume, DropOldSound);
    }

    /// <summary>The sound for the speakers, 48 kHz stereo. It never ends: without voice it is silence.</summary>
    public ISampleProvider Output { get; }

    /// <summary>The volume of everything together, 1 is unchanged.</summary>
    public float Boost
    {
        get => _volume.Volume;
        set => _volume.Volume = value;
    }

    /// <summary>The peak of what was read last, in dB.</summary>
    public float Level { get; private set; } = -100;

    void IVoiceOutput.Play(ClientAudio audio)
    {
        if (!_senders.TryGetValue(audio.OriginalClientGuid, out var sender))
        {
            if (_senders.Count >= MaxSenders) RemoveLongestSilent();
            sender = new ClientAudioProvider(_context, FindRadio);
            _senders[audio.OriginalClientGuid] = sender;
        }

        sender.LastHeard = MonotonicClock.Ticks;
        sender.AddClientAudioSamples(audio);
    }

    /// <summary>The names of senders come with the packets, so a program could make up endless ones.</summary>
    private void RemoveLongestSilent()
    {
        RemoveSender(_senders.MinBy(sender => sender.Value.LastHeard).Key);
    }

    /// <summary>Someone has left the server.</summary>
    public void RemoveSender(string guid)
    {
        // its decoder may be in use right now, so it is left to the garbage collector
        _senders.TryRemove(guid, out _);
    }

    internal void Clear()
    {
        _mix.RemoveAllMixerInputs();
        _senders.Clear();
    }

    private ITransmissionFrameSink? FindRadio(int radio)
    {
        return radio >= 0 && radio < _radios.Length ? _radios[radio] : null;
    }

    /// <summary>Before every stretch of sound: everyone hands out as much, to all radios at once.</summary>
    private void Tick(TimeSpan duration)
    {
        foreach (var sender in _senders.Values) sender.Tick(duration);
        var effects = _context.Effects;
        for (var i = 0; i < _radios.Length; i++)
        {
            _radios[i].EndTick();
            _panned[i].Pan = Math.Clamp(effects.Balance(i), -1f, 1f);
        }
    }

    private void DropOldSound()
    {
        foreach (var sender in _senders.Values) sender.Clear();
        foreach (var radio in _radios) radio.Clear();
    }

    private sealed class Ticking(ISampleProvider source, Action<TimeSpan> tick) : ISampleProvider
    {
        public WaveFormat WaveFormat => source.WaveFormat;

        public int Read(Span<float> buffer)
        {
            tick(AudioTime.OfSamples(buffer.Length / WaveFormat.Channels, WaveFormat.SampleRate));
            return source.Read(buffer);
        }
    }
}
