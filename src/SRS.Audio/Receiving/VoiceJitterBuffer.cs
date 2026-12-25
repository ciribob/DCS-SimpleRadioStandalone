using System;
using System.Buffers;
using System.Threading;
using NAudio.Wave;
using NLog;
using SRS.Audio.ThirdParty.Speex;
using SRS.Protocol;

namespace SRS.Audio.Receiving;

internal class VoiceJitterBuffer
{
    public static readonly TimeSpan JITTER_MS = TimeSpan.FromMilliseconds(400);

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private JitterBuffer<JitterBufferAudio>.Packet _packet = null;
    private readonly JitterBuffer<JitterBufferAudio> _jitter = new(Constants.OUTPUT_SEGMENT_FRAMES);

    private MissingPackets _missing = new();

    private readonly Lock _lock = new();

    private DeJitteredTransmission _lastTransmission;

    internal VoiceJitterBuffer(WaveFormat waveFormat)
    {
        WaveFormat = waveFormat;
    }

    public WaveFormat WaveFormat { get; }

    private static readonly ArrayPool<float> PCMPool = ArrayPool<float>.Shared;

    JitterBuffer<JitterBufferAudio>.Status Get(int span, out JitterBuffer<JitterBufferAudio>.Packet packet)
    {
        // #TODO: lock (_lock) with C# 13
        using (_lock.EnterScope())
        {
            return _jitter.Get(span, out packet);
        }
    }

    void Put(JitterBuffer<JitterBufferAudio>.Packet packet)
    {
        // #TODO: lock (_lock) with C# 13
        using (_lock.EnterScope())
        {
            _missing.Arrived(packet.timestamp, packet.timestamp + packet.span);
            _jitter.Put(packet);
        }
    }

    void Tick()
    {
        // #TODO: lock (_lock) with C# 13
        using (_lock.EnterScope())
        {
            _jitter.RemainingSpan(_packet != null ? _packet.span : 0);
            _jitter.Tick();
        }
    }

    /// <summary>What would still play if no packet came any more.</summary>
    internal long Waiting()
    {
        using (_lock.EnterScope())
        {
            return _jitter.Waiting + (_packet?.span ?? 0);
        }
    }

    /// <summary>For our own voice: nothing gets lost, and a gap only means that we talked on another radio.</summary>
    internal bool NeverLoses { get; init; }

    int Fill()
    {
        if (NeverLoses) return 0;

        using (_lock.EnterScope())
        {
            return _missing.Fill(_jitter.Gap);
        }
    }

    bool Available()
    {
        using (_lock.EnterScope())
        {
            return _jitter.Available;
        }
    }

    bool Hydrate()
    {
        // Hydrate the packet from the jitter buffer.
        while (_packet == null && Available())
        {
            var fill = Fill();
            if (fill > 0)
            {
                _packet = new JitterBuffer<JitterBufferAudio>.Packet { span = fill };
                break;
            }

            var status = Get(Constants.OUTPUT_SEGMENT_FRAMES, out _packet);
            switch (status)
            {
                case JitterBuffer<JitterBufferAudio>.Status.OK:
                    _lastTransmission = new DeJitteredTransmission
                    {
                        Modulation = _packet.Data.Modulation,
                        Frequency = _packet.Data.Frequency,
                        Decryptable = _packet.Data.Decryptable,
                        IsSecondary = _packet.Data.IsSecondary,
                        ReceivedRadio = _packet.Data.ReceivedRadio,
                        Volume = _packet.Data.Volume,
                        NoAudioEffects = _packet.Data.NoAudioEffects,
                        Guid = _packet.Data.Guid,
                        OriginalClientGuid = _packet.Data.OriginalClientGuid,
                        Encryption = _packet.Data.Encryption,
                        ReceivingPower = _packet.Data.ReceivingPower,
                        LineOfSightLoss = _packet.Data.LineOfSightLoss,
                        Ambient = _packet.Data.Ambient,
                    };

                    break;
                case JitterBuffer<JitterBufferAudio>.Status.Missing:
                    _packet = null;
                    break;
                default: break;
            }
        }

        return _packet != null;
    }

    int Read(Span<float> buffer)
    {
        var read = 0;
        var desired = buffer.Length;
        if (_packet != null)
        {
            // How much data from the current packet?
            var fromBuffer = Math.Min(desired, (int)_packet.span);
            if (fromBuffer > 0)
            {
                if (_packet.Data != null)
                {
                    // Want to read <fromBuffer> bytes from packet.
                    var startIndex = (int)(_packet.Data.Audio.Length - _packet.span);
                    var source = _packet.Data.Audio.AsSpan().Slice(startIndex, fromBuffer);
                    _missing.Played(source);
                    source.CopyTo(buffer);
                    _packet.span -= source.Length;
                    read += source.Length;
                }
                else
                {
                    // 'fake' packet (insertion case).
                    _missing.PlaySilence(buffer[..fromBuffer]);
                    _packet.span -= fromBuffer;
                    read += fromBuffer;
                }

                if (_packet.span == 0)
                {
                    // Drained everything available, need to rehydrate.
                    _packet = null;
                }
            }
        }

        return read;
    }

    internal ref DeJitteredTransmission Read(int count)
    {
        var pcmBuffer = PCMPool.Rent(count);
        var pcmSpan = pcmBuffer.AsSpan(0, count);
        pcmSpan.Clear();
        var read = 0;

        while (read < count)
        {
            var pcmSlice = pcmSpan.Slice(read);
            read += Read(pcmSlice);

            if (!Hydrate())
            {
                // Starved.
                break;
            }
        }

        if (read < count && _missing.PlayEnd(pcmSpan[read..])) read = count;
        Tick();


        _lastTransmission.PCMAudioLength = read;

        if (read > 0)
        {
            _lastTransmission.PCMMonoAudio = pcmBuffer;
        }

        else
        {
            _lastTransmission.PCMMonoAudio = null;
            PCMPool.Return(pcmBuffer);
        }


        return ref _lastTransmission;
    }

    internal void AddSamples(JitterBufferAudio jitterBufferAudio)
    {
        // External tools (like DCS radio) may send data at their own rhythm.
        // Assuming it's constant (at least), we should be able to honor them just fine.
        //Debug.Assert(jitterBufferAudio.Audio.Length == Constants.OUTPUT_SEGMENT_FRAMES);
        var timestamp = jitterBufferAudio.PacketNumber * (ulong)jitterBufferAudio.Audio.Length;
        Put(new()
        {
            Data = jitterBufferAudio,
            timestamp = (long)timestamp,
            span = jitterBufferAudio.Audio.Length,
        });
    }

    /// <summary>Forgets what hasn't been played. Only for the thread that reads.</summary>
    internal void Clear()
    {
        using (_lock.EnterScope())
        {
            _packet = null;
            _jitter.Reset();
            _missing = new MissingPackets();
        }
    }

    internal void Dispose(ref DeJitteredTransmission transmission)
    {
        if (transmission.PCMMonoAudio != null)
        {
            PCMPool.Return(transmission.PCMMonoAudio);
            transmission.PCMMonoAudio = null;
            transmission.PCMAudioLength = 0;
        }
    }
}