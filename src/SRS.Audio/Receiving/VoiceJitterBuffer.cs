using System;
using System.Threading;
using NLog;
using SRS.Audio.ThirdParty.Opus.Core;
using SRS.Audio.ThirdParty.Speex;
using SRS.Protocol;

namespace SRS.Audio.Receiving;

/// <summary>
///     Puts the packets of one sender in order, and decodes them only when it is their turn. Opus makes up for those that
///     are missing. Times are in ms.
/// </summary>
internal sealed class VoiceJitterBuffer : IDisposable
{
    private const int EndOfTransmission = 400;

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly OpusDecoder _decoder = OpusDecoder.Create(Constants.OUTPUT_SAMPLE_RATE, 1);
    private readonly JitterBuffer<ClientAudio> _jitter = new(Constants.OUTPUT_AUDIO_LENGTH_MS);
    private readonly Lock _decoding = new();
    private readonly Lock _lock = new();

    // what is decoded, but not read yet
    private float[] _decoded = new float[Constants.OUTPUT_SEGMENT_FRAMES];
    private int _decodedCount;

    private TransmissionDescriptor _descriptor = new() { Receivers = [] };
    private bool _disposed;
    private long _lastArrived; // what is missing after this isn't lost, but still to come
    private double _silence; // played while nothing was waiting: that much of a gap needn't be filled any more

    public void Dispose()
    {
        // somebody can leave while the sound thread decodes them
        lock (_decoding)
        {
            _disposed = true;
            _decoder.Dispose();
        }
    }

    /// <summary>From any thread. The sound isn't decoded here, as the packets can be out of order.</summary>
    public void AddSamples(ClientAudio audio)
    {
        // External tools (like DCS radio) may send packets of another length. Assuming it's constant (at least), we should
        // be able to honor them just fine.
        var samples = OpusPacket.GetSamplesCount(audio.EncodedAudio, _decoder.OutputSamplingRate);
        var span = (long)AudioTime.OfSamples(samples, _decoder.OutputSamplingRate).TotalMilliseconds;
        var timestamp = unchecked((long)audio.PacketNumber * span);
        lock (_lock)
        {
            // The packet numbers come from other programs. A wrong one, far ahead, would have us make up all the voice in
            // between, for hours, and one that starts again at 1 could stay silent. So more than 400 ms away from the last
            // one, either way, is a new transmission. Normal losses and delays stay below that.
            if (Math.Abs((double)timestamp - _lastArrived) > EndOfTransmission)
            {
                _jitter.Reset();
                _lastArrived = timestamp;
            }

            _lastArrived = Math.Max(_lastArrived, timestamp);
            _jitter.Put(new JitterBuffer<ClientAudio>.Packet
                { Data = audio, timestamp = timestamp, span = span });
        }
    }

    /// <summary>The next stretch of sound, or less if there isn't enough. Always from the same thread.</summary>
    public JitterFrame Read(TimeSpan duration)
    {
        var voice = new PooledArray<float>(duration.TotalSamples(_decoder.OutputSamplingRate));
        lock (_decoding)
        {
            try
            {
                voice.Length = _disposed ? 0 : Read(voice.Span);
            }
            catch (Exception ex)
            {
                // somebody sends broken packets: no reason for everyone else to become silent, or for the next packet
                Logger.Warn(ex, "Unable to decode a voice");
                voice.Length = 0;
                _decodedCount = 0;
            }
        }

        return new JitterFrame { Descriptor = _descriptor, Voice = voice };
    }

    /// <summary>Forgets what hasn't been played. Only for the thread that reads.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            _jitter.Reset();
        }

        _decodedCount = 0;
    }

    private int Read(Span<float> samples)
    {
        var read = TakeDecoded(samples);
        while (read < samples.Length)
        {
            var wanted = AudioTime.OfSamples(samples.Length - read, _decoder.OutputSamplingRate).TotalMilliseconds;
            if (Take(wanted) is not var (status, packet)) break;

            if (status == JitterBuffer<ClientAudio>.Status.OK) Decode(packet);
            else MakeUp((int)packet.span, status == JitterBuffer<ClientAudio>.Status.Missing);
            read += TakeDecoded(samples[read..]);
        }

        return read;
    }

    /// <summary>
    ///     The next packet, or null if none is waiting. The jitter buffer isn't asked then: that would move its position
    ///     on, and what arrives next would be too late and dropped. That costs the start of a call that follows soon after
    ///     another, or the voice after a lost packet.
    /// </summary>
    private (JitterBuffer<ClientAudio>.Status, JitterBuffer<ClientAudio>.Packet)? Take(double wanted)
    {
        lock (_lock)
        {
            if (!_jitter.Available)
            {
                _silence += wanted;
                return null;
            }

            var status = _jitter.Get((int)Math.Ceiling(wanted), out var packet);
            _jitter.Tick();
            if (status != JitterBuffer<ClientAudio>.Status.Missing)
            {
                _silence = 0;
                return (status, packet);
            }

            // A packet was lost and a later one is here. The silence while we waited for it was heard already: with that
            // filled in as well, each lost packet would delay the voice a little more.
            var heard = Math.Min(packet.span, (long)_silence);
            packet.span -= heard;
            _silence -= heard;
            return packet.timestamp > _lastArrived ? null : (status, packet);
        }
    }

    private void Decode(JitterBuffer<ClientAudio>.Packet packet)
    {
        var count = _decoder.GetSamplesCount(packet.Data.EncodedAudio);
        _decodedCount = _decoder.DecodeFloat(packet.Data.EncodedAudio, Room(count));
        _descriptor = new TransmissionDescriptor
        {
            Ambient = packet.Data.Ambient,
            Guid = packet.Data.ClientGuid,
            OriginalClientGuid = packet.Data.OriginalClientGuid,
            Receivers = packet.Data.Receivers
        };
    }

    /// <summary>For a packet that didn't come, or to have more waiting from now on.</summary>
    /// <param name="conceal">Opus continues the voice for up to 120 ms, and fades it out. Otherwise it is silence.</param>
    private void MakeUp(int milliseconds, bool conceal)
    {
        var count = TimeSpan.FromMilliseconds(milliseconds).TotalSamples(_decoder.OutputSamplingRate);
        var room = Room(count);
        room.Clear();
        // Opus only does certain lengths
        foreach (var length in OpusDecoder.FrameSizes)
        {
            var frame = length.TotalSamples(_decoder.OutputSamplingRate);
            if (!conceal || room.Length < frame) continue;
            _decoder.DecodeFloat([], room[..frame]);
            break; // what is left stays silent
        }

        _decodedCount = count;
    }

    private Span<float> Room(int count)
    {
        if (_decoded.Length < count) _decoded = new float[count];
        return _decoded.AsSpan(0, count);
    }

    private int TakeDecoded(Span<float> samples)
    {
        var count = Math.Min(_decodedCount, samples.Length);
        _decoded.AsSpan(0, count).CopyTo(samples);
        _decodedCount -= count;
        // what is left always starts at the beginning
        Array.Copy(_decoded, count, _decoded, 0, _decodedCount);
        return count;
    }
}
