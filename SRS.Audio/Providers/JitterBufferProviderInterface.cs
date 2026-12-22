using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility.Speex;
using NAudio.Wave;
using NLog;
using System;
using System.Buffers;
using System.Threading;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;

internal class JitterBufferProviderInterface
{
    public static readonly TimeSpan JITTER_MS = TimeSpan.FromMilliseconds(400);

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();

    private JitterBuffer<JitterBufferAudio>.Packet _packet = null;
    private readonly JitterBuffer<JitterBufferAudio> _jitter = new(Constants.OUTPUT_SEGMENT_FRAMES)
    {
        MayShorten = false // it would do that in the middle of words. CatchUp doesn't
    };


    private readonly CatchUp _catchUp = new();
    private readonly MissingPackets _missing = new();
    private int _tooLate;

    private readonly Lock _lock = new();

    private DeJitteredTransmission lastTransmission;

    internal JitterBufferProviderInterface(WaveFormat waveFormat)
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
            if (packet.timestamp + packet.span <= _jitter.PointerTimestamp) _tooLate = 1;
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
                    lastTransmission = new DeJitteredTransmission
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
            if (_packet.Data != null && _catchUp.Skip(_packet.Data.Audio.AsSpan(^(int)_packet.span..)))
                _packet.span -= CatchUp.Block;

            // How much data from the current packet?
            var fromBuffer = Math.Min(desired, (int)_packet.span);
            // in small steps, to look for quiet places in between
            if (_catchUp.Needed) fromBuffer = Math.Min(fromBuffer, CatchUp.Block);
            if (fromBuffer > 0)
            {
                if (_packet.Data != null)
                {
                    // Want to read <fromBuffer> bytes from packet.
                    var startIndex = (int)(_packet.Data.Audio.Length - _packet.span);
                    var source = _packet.Data.Audio.AsSpan().Slice(startIndex, fromBuffer);
                    _missing.Played(source);
                    source.CopyTo(buffer);
                    _catchUp.Played(source);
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

        var got = read;
        if (read < count && _missing.PlayEnd(pcmSpan[read..])) read = count;
        Tick();
        _catchUp.Read(count, got, Waiting(), Interlocked.Exchange(ref _tooLate, 0) > 0);


        lastTransmission.PCMAudioLength = read;

        if (read > 0)
        {
            lastTransmission.PCMMonoAudio = pcmBuffer;
        }

        else
        {
            lastTransmission.PCMMonoAudio = null;
            PCMPool.Return(pcmBuffer);
        }


        return ref lastTransmission;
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