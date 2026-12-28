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
    // silent for this long, the next packet starts afresh, whatever its number is
    private const int EndOfTransmission = 400;

    // nobody loses this much and goes on in the same transmission. The numbers come from another player's program
    private const int LongestGap = 1000;

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly OpusDecoder _decoder = OpusDecoder.Create(Constants.OUTPUT_SAMPLE_RATE, 1);
    private readonly JitterBuffer<ClientAudio> _jitter = new(Constants.OUTPUT_AUDIO_LENGTH_MS);
    private readonly Lock _lock = new();

    // what is decoded, but not read yet
    private float[] _decoded = new float[Constants.OUTPUT_SEGMENT_FRAMES];
    private int _decodedCount;

    private TransmissionDescriptor _descriptor = new() { Receivers = [] };
    private double _silence;

    public void Dispose()
    {
        _decoder.Dispose();
    }

    /// <summary>From any thread. The sound isn't decoded here, as the packets can be out of order.</summary>
    public void AddSamples(ClientAudio audio)
    {
        // External tools (like DCS radio) may send packets of another length. Assuming it's constant (at least), we should
        // be able to honor them just fine.
        var samples = OpusPacket.GetSamplesCount(audio.EncodedAudio, _decoder.OutputSamplingRate);
        var span = (long)AudioTime.OfSamples(samples, _decoder.OutputSamplingRate).TotalMilliseconds;
        if (span <= 0) return; // not Opus

        lock (_lock)
        {
            _jitter.Put(new JitterBuffer<ClientAudio>.Packet
                { Data = audio, timestamp = unchecked((long)audio.PacketNumber * span), span = span });
        }
    }

    /// <summary>The next stretch of sound, or less if there isn't enough. Always from the same thread.</summary>
    public JitterFrame Read(TimeSpan duration)
    {
        var voice = new PooledArray<float>(duration.TotalSamples(_decoder.OutputSamplingRate));
        try
        {
            voice.Length = Read(voice.Span);
        }
        catch (Exception ex)
        {
            // somebody sends broken packets: no reason for everyone else to become silent
            Logger.Warn(ex, "Unable to decode a voice");
            voice.Length = 0;
            Clear();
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
            if (!Next(wanted, out var status, out var packet)) break;

            _silence = 0;
            if (status == JitterBuffer<ClientAudio>.Status.OK) Decode(packet);
            else MakeUp((int)packet.span, status == JitterBuffer<ClientAudio>.Status.Missing);
            read += TakeDecoded(samples[read..]);
        }

        return read;
    }

    /// <returns>False if there is nothing more to play now.</returns>
    private bool Next(double wanted, out JitterBuffer<ClientAudio>.Status status,
        out JitterBuffer<ClientAudio>.Packet packet)
    {
        lock (_lock)
        {
            if (_jitter.Gap is not { } gap)
            {
                status = default;
                packet = null;
                // what comes next follows on from here, unless this was the end
                if (_silence < EndOfTransmission && _silence + wanted >= EndOfTransmission) _jitter.Reset();
                _silence += wanted;
                return false;
            }

            // the time that is missing has passed already, or is made up
            if (gap > LongestGap) _jitter.Skip(gap);
            else if (gap > 0 && _silence > 0) _jitter.Skip(Math.Min(gap, (long)_silence));

            status = _jitter.Get(Math.Max(1, (int)Math.Ceiling(wanted)), out packet);
            _jitter.Tick();
            return true;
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
    /// <param name="conceal">Opus continues the voice, and fades it out. Otherwise it is silence.</param>
    private void MakeUp(int milliseconds, bool conceal)
    {
        var count = TimeSpan.FromMilliseconds(milliseconds).TotalSamples(_decoder.OutputSamplingRate);
        var room = Room(count);
        room.Clear();
        // Opus only does certain lengths
        foreach (var length in OpusDecoder.FrameSizes)
        {
            var frame = length.TotalSamples(_decoder.OutputSamplingRate);
            while (conceal && room.Length >= frame) room = room[_decoder.DecodeFloat([], room[..frame])..];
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
