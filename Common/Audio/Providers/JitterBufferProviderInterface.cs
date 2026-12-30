using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility.Speex;
using NAudio.Wave;
using NLog;
using System;
using System.Buffers;
using System.Diagnostics;
using System.Threading;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;

using ClientAudioJitter = JitterBuffer<ClientAudio>;

public sealed class JitterBufferProviderInterface : IDisposable
{

    public static readonly TimeSpan JITTER_MS = TimeSpan.FromMilliseconds(400);

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ClientAudioJitter _jitter = new((int)Constants.OutputAudioDuration.TotalMilliseconds);
    private readonly OpusDecoder _decoder = OpusDecoder.Create(Constants.OUTPUT_SAMPLE_RATE, 1);

    // For decoder stability, we cache the decoded samples.
    // The audio metadata can be kept separate.
    // We also assume that any changes would be 'minor', ie change in ambient volume etc,
    // Since a given jitter buffer should be bound to a particular receiver.
    private float[] _samples = new float[Constants.OUTPUT_SEGMENT_FRAMES];
    private int _buffered = 0;

    private TransmissionDescriptor _descriptor = new();

    /// <summary>
    /// Highest received timestamp.
    /// Used to infer when the stream has most likely terminated.
    /// </summary>
    private double _lastAvailableTimestamp;
    // Milliseconds of silence played while nothing was waiting. Used to avoid filling the same gap twice.
    private double _silence;
    private int disposedValue;
    // A client can leave while the sound thread decodes them. Freeing the decoder under it crashes the program.
    private readonly Lock _decoderLock = new();
    private readonly Lock _lock = new();

    public JitterBufferProviderInterface(WaveFormat waveFormat)
    {
        WaveFormat = waveFormat;
    }

    public WaveFormat WaveFormat { get; }

    private static readonly ArrayPool<float> PCMPool = ArrayPool<float>.Shared;

    /// <summary>
    /// Gets the next packet, but only if one is waiting.
    /// Calling Get on an empty jitter buffer still moves its read position forward. The next packet to arrive
    /// is then behind that position, counts as too late and is dropped. Players would lose the start of a call
    /// that follows soon after another, or the voice after a lost packet. 2.5.0.0 had the same check.
    /// </summary>
    /// <returns>False if nothing is waiting.</returns>
    bool TryGet(TimeSpan desired, out ClientAudioJitter.Status status, out ClientAudioJitter.Packet packet)
    {
        lock (_lock)
        {
            if (!_jitter.Available)
            {
                _silence += desired.TotalMilliseconds;
                status = default;
                packet = null;
                return false;
            }

            status = _jitter.Get((int)Math.Ceiling(desired.TotalMilliseconds), out packet);
            _jitter.Tick();
            if (status == ClientAudioJitter.Status.Missing)
            {
                // A packet was lost and a later one is here. While we waited for it, players already heard silence.
                // Only fill in the rest of the gap, or each lost packet would delay the voice a little more.
                var heard = Math.Min(packet.span, (long)_silence);
                packet.span -= heard;
                _silence -= heard;
            }
            else
            {
                _silence = 0;
            }

            return true;
        }
    }

    void Put(ClientAudioJitter.Packet packet)
    {
        lock (_lock)
        {
            // The packet numbers come from other programs. A wrong one, far ahead, would have us make up all the
            // voice in between, for hours, and one that starts again at 1 could stay silent. So more than JITTER_MS
            // away from the last one, either way, is a new transmission. Normal losses and delays stay below that.
            if (Math.Abs(packet.timestamp - _lastAvailableTimestamp) > JITTER_MS.TotalMilliseconds)
            {
                _jitter.Reset();
                _lastAvailableTimestamp = packet.timestamp;
            }

            _lastAvailableTimestamp = Math.Max(_lastAvailableTimestamp, packet.timestamp);
            _jitter.Put(packet);
        }
    }

    int Read(Span<float> samples)
    {
        // First, drain from what we have currently buffered.
        var totalDecoded = DrainFromCache(samples);

        while (totalDecoded < samples.Length)
        {
            Debug.Assert(_buffered == 0);
            var wantStop = false;

            // If we're entering here, then we've drained any pending audio.
            // Hydrate from the jitter queue best we can.
            var destination = samples.Slice(totalDecoded);
            var desiredDuration = Constants.SamplesToTimeSpan(destination.Length, _decoder.OutputSamplingRate);
            if (!TryGet(desiredDuration, out var status, out var packet)) break;

            switch (status)
            {
                case ClientAudioJitter.Status.OK:
                    {
                        var availableSamples = TimeSpan.FromMilliseconds(packet.span).TotalSamples(_decoder.OutputSamplingRate);

                        if (availableSamples <= destination.Length)
                        {
                            // Will consume the whole packet - direct to target.
                            var decoded = _decoder.DecodeFloat(packet.Data.EncodedAudio, destination.Slice(0, availableSamples));
                            Debug.Assert(decoded == availableSamples);

                            // Extend the current range.
                            totalDecoded += decoded;
                        }
                        else
                        {
                            Debug.Assert(_buffered == 0);
                            // Intermediate buffer required.
                            if (_samples.Length < availableSamples)
                            {
                                Array.Resize(ref _samples, availableSamples);
                            }

                            _buffered = _decoder.DecodeFloat(packet.Data.EncodedAudio, _samples.AsSpan(0, availableSamples));
                            Debug.Assert(_buffered == availableSamples);

                            var copied = DrainFromCache(destination);
                            Debug.Assert(copied == destination.Length);

                            totalDecoded += copied;

                            // The packet had more audio than the caller was able to chew - we should be exiting the loop.
                        }

                        _descriptor = new()
                        {
                            Ambient = packet.Data.Ambient,
                            Unit = packet.Data.Unit,
                            Guid = packet.Data.ClientGuid,
                            OriginalClientGuid = packet.Data.OriginalClientGuid,
                            Receivers = packet.Data.Receivers,
                        };
                    }
                    break;

                case ClientAudioJitter.Status.Insertion:
                    {
                        // speex jitter wants interpolation, let's give it.
                        var requestedSamples = TimeSpan.FromMilliseconds(packet.span).TotalSamples(_decoder.OutputSamplingRate);
                        Debug.Assert(requestedSamples > 0);
                        if (requestedSamples <= destination.Length)
                        {
                            // Assume continuity with the previous audio settings.
                            destination.Slice(0, requestedSamples).Clear();
                            totalDecoded += requestedSamples;
                        }
                        else
                        {
                            // Need to buffer the insert!
                            Debug.Assert(_buffered == 0);
                            // Since we're just faking out the data here...
                            destination.Clear();

                            totalDecoded += destination.Length;

                            _buffered = requestedSamples - destination.Length;
                            if (_samples.Length < _buffered)
                            {
                                Array.Resize(ref _samples, _buffered);
                            }

                            _samples.AsSpan(0, _buffered).Clear();
                        }
                    }
                    break;
                case ClientAudioJitter.Status.Missing:
                    {
                        var availableSamples = TimeSpan.FromMilliseconds(packet.span).TotalSamples(_decoder.OutputSamplingRate);
                        // Starving if we are processing missed packets in the future.
                        // TODO: We should account for network stability and predictability here as well.
                        // For instance, if packets constantly arrive out of order we may want to give a better chance.
                        wantStop = packet.timestamp > _lastAvailableTimestamp; // Actual starvation, nothing we can send.
                        if (!wantStop)
                        {
                            // Proper missing packet - need to tell the decoder.
                            var frameSize = 0;
                            foreach (var frameSpan in OpusDecoder.FrameSizes)
                            {
                                var frameSamples = frameSpan.TotalSamples(_decoder.OutputSamplingRate);
                                if (availableSamples >= frameSamples)
                                {
                                    frameSize = frameSamples;
                                    break;
                                }
                            }

                            var remainingPostFrame = availableSamples - frameSize;
                            if (availableSamples <= destination.Length)
                            {
                                // Everything fits.
                                if (frameSize > 0)
                                {
                                    // And we can notify the decoder.
                                    var decoded = _decoder.DecodeFloat(ReadOnlySpan<byte>.Empty, destination.Slice(0, frameSize));
                                    Debug.Assert(decoded == frameSize);
                                }

                                // Zero out the remainder.
                                destination.Slice(frameSize, remainingPostFrame).Clear();
                                totalDecoded += availableSamples;
                            }
                            else
                            {
                                Debug.Assert(_buffered == 0);
                                // Need to buffer the missing packet!
                                if (_samples.Length < availableSamples)
                                {
                                    Array.Resize(ref _samples, availableSamples);
                                }

                                if (frameSize > 0)
                                {
                                    _buffered = _decoder.DecodeFloat(ReadOnlySpan<byte>.Empty, _samples.AsSpan(0, frameSize));
                                    Debug.Assert(_buffered == frameSize);
                                }

                                _samples.AsSpan(frameSize, remainingPostFrame).Clear();
                                _buffered += remainingPostFrame;
                                var copied = DrainFromCache(destination);
                                totalDecoded += copied;
                            }
                        }
                    }
                    break;
            }

            if (wantStop)
            {
                break;
            }
        }

        return totalDecoded;
    }

    public JitterFrame Read(TimeSpan duration)
    {
        var pcmBuffer = new Helpers.PooledArray<float>(duration.TotalSamples(_decoder.OutputSamplingRate));
        lock (_decoderLock)
        {
            try
            {
                // The background thread can dispose this client while the audio thread is still ticking it:
                // if disposal won the lock, return silence rather than reading the disposed decoder.
                pcmBuffer.Length = disposedValue != 0 ? 0 : Read(pcmBuffer.Span);
            }
            catch (Exception e)
            {
                // Somebody sends broken packets. An exception here would end playback for everyone else too.
                Logger.Warn(e, "Unable to decode a voice");
                pcmBuffer.Length = 0;
                _buffered = 0;
            }
        }

        return new()
        {
            Descriptor = _descriptor with { },
            Voice = pcmBuffer
        };
    }

    public void AddSamples(ClientAudio audio)
    {
        // External tools (like DCS radio) may send data at their own rhythm.
        // Assuming it's constant (at least), we should be able to honor them just fine.
        //Debug.Assert(jitterBufferAudio.Audio.Length == Constants.OUTPUT_SEGMENT_FRAMES);

        // We cannot decode here since we may have out of order packets...
        var duration = Constants.SamplesToTimeSpan(OpusPacket.GetSamplesCount(audio.EncodedAudio, _decoder.OutputSamplingRate), _decoder.OutputSamplingRate);
        var timestamp = (long)audio.PacketNumber * (long)duration.TotalMilliseconds;
        Put(new()
        {
            Data = audio,
            timestamp = timestamp,
            span = (long)duration.TotalMilliseconds,
        });
    }

    private int DrainFromCache(Span<float> destination)
    {
        // Copy the requested amount from the buffer into the destination
        // Shift elements in our array so they're at the front.
        var copiedCount = Math.Min(_buffered, destination.Length);
        _samples.AsSpan(0, copiedCount).CopyTo(destination);
        Array.Copy(_samples, copiedCount, _samples, 0, _buffered - copiedCount);
        _buffered = _buffered - copiedCount;

        return copiedCount;
    }

    private void Dispose(bool disposing)
    {
        if (Interlocked.Exchange(ref disposedValue, 1) == 0)
        {
            if (disposing)
            {
                lock (_decoderLock)
                {
                    _decoder.Dispose();
                }
            }
        }
    }

    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}