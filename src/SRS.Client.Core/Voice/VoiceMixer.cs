using System;
using System.Collections.Concurrent;
using NAudio.Wave;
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
    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly IClientAudioContext _context;
    private readonly SRSMixingSampleProvider _mix;
    private readonly RadioMixingProvider[] _radios = new RadioMixingProvider[Constants.MAX_RADIOS];
    private readonly ConcurrentDictionary<string, ClientAudioProvider> _senders = new();
    private readonly VolumeSampleProviderWithPeak _volume;

    internal VoiceMixer(IClientAudioContext context, AudioRecordingManager recording)
    {
        _context = context;
        var format = WaveFormat.CreateIeeeFloatWaveFormat(Constants.OUTPUT_SAMPLE_RATE, 2);
        _mix = new SRSMixingSampleProvider(format) { ReadFully = true };
        for (var i = 0; i < _radios.Length; i++)
        {
            _radios[i] = new RadioMixingProvider(format, i, context, recording);
            _mix.AddMixerInput(_radios[i]);
        }

        _volume = new VolumeSampleProviderWithPeak(_mix,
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
            sender = new ClientAudioProvider(_context);
            _senders[audio.OriginalClientGuid] = sender;
            foreach (var radio in _radios) radio.AddMixerInput(sender);
        }

        sender.AddClientAudioSamples(audio);
    }

    public void TransmissionStarted(int radio, bool encrypted, Modulation modulation)
    {
        _radios[radio].PlaySoundEffectStartTransmit(encrypted, modulation);
    }

    public void TransmissionEnded(int radio, Modulation modulation)
    {
        _radios[radio].PlaySoundEffectEndTransmit(modulation);
    }

    /// <summary>Someone has left the server.</summary>
    public void RemoveSender(string guid)
    {
        if (!_senders.TryRemove(guid, out var sender)) return;

        try
        {
            foreach (var radio in _radios) radio.RemoveMixerInput(sender);
        }
        catch (Exception ex)
        {
            Logger.Error(ex, "Error removing client input");
        }
    }

    internal void Clear()
    {
        foreach (var radio in _radios) radio.RemoveAllMixerInputs();
        _mix.RemoveAllMixerInputs();
        _senders.Clear();
    }

    private void DropOldSound()
    {
        foreach (var sender in _senders.Values) sender.Clear();
        foreach (var radio in _radios) radio.Clear();
    }

    /// <summary>
    ///     After a time without speakers, what was said meanwhile must not play: it would also keep everything behind it
    ///     that late.
    /// </summary>
    private sealed class CurrentSound(ISampleProvider source, Action dropOld) : ISampleProvider
    {
        private static readonly TimeSpan Break = TimeSpan.FromSeconds(1);
        private long _lastRead;

        public WaveFormat WaveFormat => source.WaveFormat;

        public int Read(float[] buffer, int offset, int count)
        {
            var now = MonotonicClock.Ticks;
            if (_lastRead != 0 && now - _lastRead > Break.Ticks) dropOld();
            _lastRead = now;
            return source.Read(buffer, offset, count);
        }
    }
}