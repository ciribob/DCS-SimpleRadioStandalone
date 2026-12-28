using System;
using System.Collections.Generic;
using NAudio.Wave;
using NLog;
using SRS.Audio.Noise;
using SRS.Audio.Receiving;
using SRS.Audio.Recording;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace SRS.Audio.Mixing;

/// <summary>
///     What the player hears on one radio: the voices it receives, with its noise and effects, and its tones. Mono, and
///     silence while there is nothing. Everything here happens on the thread that reads.
/// </summary>
internal sealed class RadioMixingProvider : ISampleProvider, ITransmissionFrameSink
{
    // below this the noise model doesn't apply
    private const double MinimumNoiseFrequency = 100_000;

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly IClientAudioContext _context;
    private readonly ClientEffectsPipeline _pipeline;
    private readonly int _radioId;
    private readonly RecorderTap _recorder;
    private readonly RadioToneProvider _tones;

    private readonly INoiseProvider _atmosphere =
        new ITU_P372_18_NoiseProvider { SampleRate = Constants.OUTPUT_SAMPLE_RATE };

    private readonly INoiseProvider _deviceNoise =
        new RadioDeviceNoiseProvider { SampleRate = Constants.OUTPUT_SAMPLE_RATE };

    // what came at the same time belongs together. Tones play first, so there can be several of these
    private readonly Queue<List<TransmissionFrame>> _waiting = new();
    private List<TransmissionFrame> _arriving = [];

    private int _availableInBuffer;
    private float[] _mixBuffer = new float[Constants.OUTPUT_SEGMENT_FRAMES];
    private bool _receiving;
    private Modulation _sendingModulation;
    private bool _transmitting;

    public RadioMixingProvider(int radioId, IClientAudioContext context, AudioRecordingManager recording)
    {
        _radioId = radioId;
        _context = context;
        _pipeline = new ClientEffectsPipeline(context);
        _recorder = new RecorderTap(context, recording, radioId);
        _tones = new RadioToneProvider(context, radioId);
    }

    public WaveFormat WaveFormat => AudioTime.OutputFormat;

    /// <summary>A stretch of one voice, to be played together with what else comes before <see cref="EndTick" />.</summary>
    public void AddTransmissionFrame(TransmissionFrame frame)
    {
        _arriving.Add(frame);
    }

    /// <summary>Every voice has passed on what it has for now.</summary>
    public void EndTick()
    {
        if (_arriving.Count == 0) return;
        _waiting.Enqueue(_arriving);
        _arriving = [];
    }

    public int Read(Span<float> buffer)
    {
        var requested = buffer.Length;
        var radio = _context.Radio(_radioId);
        UpdateOwnTones(radio);

        while (true)
        {
            buffer = buffer[_tones.ReadSent(buffer)..];
            buffer = buffer[_tones.ReadReceived(buffer)..];
            buffer = buffer[ReadMixBuffer(buffer)..];
            if (buffer.IsEmpty) break;

            if (_waiting.TryDequeue(out var frames)) Receive(frames, radio);
            else if (!_tones.ReceivingEnded()) break;
        }

        buffer.Clear();

        if (buffer.Length == requested && _receiving)
        {
            _receiving = false;
            _context.ReceivingEnded(_radioId);
        }

        return requested;
    }

    /// <summary>Forgets what hasn't been played. Only for the thread that reads.</summary>
    public void Clear()
    {
        _tones.Clear();
        _availableInBuffer = 0;
        EndTick();
        while (_waiting.TryDequeue(out var frames))
            foreach (var frame in frames)
                frame.Dispose();
    }

    private void UpdateOwnTones(TunedRadio radio)
    {
        if (radio.Sending == _transmitting) return;
        _transmitting = radio.Sending;
        if (radio.Sending)
        {
            _sendingModulation = radio.Modulation;
            _tones.TransmissionStarted(radio.Encrypted, radio.Modulation);
        }
        else if (!_context.IsSending) // otherwise the player goes on, on another radio
        {
            _tones.TransmissionEnded(_sendingModulation);
        }
    }

    private void Receive(List<TransmissionFrame> frames, TunedRadio radio)
    {
        try
        {
            var encrypted = false;
            var longest = 0;
            foreach (var frame in frames)
            {
                longest = Math.Max(longest, frame.Audio.Length);
                encrypted |= frame.Receiver is { Decryptable: true, HasEncryption: true };
            }

            _tones.ReceivingStarted(encrypted, frames[0].Receiver.Modulation);
            Report(frames);
            Mix(frames, longest, radio);
        }
        catch (Exception e)
        {
            Logger.Error(e, "Error mixing segments");
        }
        finally
        {
            foreach (var frame in frames) frame.Dispose();
        }
    }

    private void Report(List<TransmissionFrame> frames)
    {
        // somebody on guard is more important. What can't be decrypted is only noise
        var heard = frames.Find(frame => frame.Receiver is { Decryptable: true, IsSecondary: true }) ??
                    frames.Find(frame => frame.Receiver.Decryptable);
        if (heard == null) return;

        _receiving = true;
        _context.Receiving(_radioId, heard.Guid, heard.Receiver.IsSecondary);
    }

    private void Mix(List<TransmissionFrame> frames, int length, TunedRadio radio)
    {
        // whatever is left over + incoming audio
        if (_mixBuffer.Length < _availableInBuffer + length) Array.Resize(ref _mixBuffer, _availableInBuffer + length);
        var target = _mixBuffer.AsSpan(_availableInBuffer, length);
        target.Clear();

        using var atmosphere = new PooledArray<float>(length);
        using var device = new PooledArray<float>(length);
        var noisy = _context.Effects.RadioBackgroundNoise;
        var time = AudioTime.OfSamples(length, WaveFormat.SampleRate);
        if (noisy && IsAnalog(radio.Modulation) && double.IsFinite(radio.Frequency) &&
            radio.Frequency >= MinimumNoiseFrequency)
        {
            _atmosphere.Advance(time);
            atmosphere.Length = _atmosphere.Read(atmosphere.Span, radio.Frequency);
        }
        else
        {
            atmosphere.Length = 0;
        }

        if (noisy && HasDeviceNoise(radio.Modulation))
        {
            _deviceNoise.Advance(time);
            device.Length = _deviceNoise.Read(device.Span, radio.Frequency);
        }
        else
        {
            device.Length = 0;
        }

        _pipeline.ProcessSegments(target, frames, atmosphere.Span, device.Span, radio.Model);
        SampleMath.ClipArray(target);
        _availableInBuffer += length;

        _recorder.Record(frames, length, atmosphere.Span, device.Span, radio.Model);
    }

    private static bool IsAnalog(Modulation modulation)
    {
        return modulation is Modulation.AM or Modulation.FM or Modulation.HAVEQUICK or Modulation.SINCGARS;
    }

    private static bool HasDeviceNoise(Modulation modulation)
    {
        return modulation is not (Modulation.DISABLED or Modulation.SATCOM or Modulation.MIDS);
    }

    private int ReadMixBuffer(Span<float> buffer)
    {
        var count = Math.Min(buffer.Length, _availableInBuffer);
        if (count == 0) return 0;

        _mixBuffer.AsSpan(0, count).CopyTo(buffer);
        _availableInBuffer -= count;
        // what is left always starts at the beginning
        Array.Copy(_mixBuffer, count, _mixBuffer, 0, _availableInBuffer);
        return count;
    }
}
