using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility.Speex;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using NAudio.Wave;
using NLog;
using System;
using System.Buffers;
using System.Diagnostics;
using System.Threading;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;

using ClientAudioJitter = JitterBuffer<ClientAudio>;

public class JitterBufferProviderInterface
{

    public static readonly TimeSpan JITTER_MS = TimeSpan.FromMilliseconds(400);

    private static readonly Logger Logger = LogManager.GetCurrentClassLogger();
    private readonly ClientAudioJitter _jitter = new(Constants.OUTPUT_SEGMENT_FRAMES);
    private readonly OpusDecoder _decoder = OpusDecoder.Create(Constants.OUTPUT_SAMPLE_RATE, 1);

    // For decoder stability, we cache the decoded samples.
    // The audio metadata can be kept separate.
    // We also assume that any changes would be 'minor', ie change in ambient volume etc,
    // Since a given jitter buffer should be bound to a particular receiver.
    private float[] _samples = new float[Constants.OUTPUT_SEGMENT_FRAMES];
    private int _buffered = 0;

    private TransmissionDescriptor _descriptor;

    /// <summary>
    /// Highest received timestamp.
    /// Used to infer when the stream has most likely terminated.
    /// </summary>
    private double LastAvailableTimestamp;


    private readonly Lock _lock = new();

    private DeJitteredTransmission lastTransmission;

    public JitterBufferProviderInterface(WaveFormat waveFormat)
    {
        WaveFormat = waveFormat;
    }

    public WaveFormat WaveFormat { get; }

    private static readonly ArrayPool<float> PCMPool = ArrayPool<float>.Shared;

    ClientAudioJitter.Status Get(TimeSpan desired, out ClientAudioJitter.Packet packet)
    {
        lock (_lock)
        {
            var status = _jitter.Get((int)desired.TotalMilliseconds, out packet);
            _jitter.Tick();
            return status;
        }
    }

    void Put(ClientAudioJitter.Packet packet)
    {
        LastAvailableTimestamp = Math.Max(LastAvailableTimestamp, packet.timestamp);
        lock (_lock)
        {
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
            switch (Get(desiredDuration, out var packet))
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
                            Decryptable = packet.Data.Decryptable,
                            Encryption = packet.Data.Encryption,
                            Frequency = packet.Data.Frequency,
                            Guid = packet.Data.ClientGuid,
                            IsSecondary = packet.Data.IsSecondary,
                            LineOfSightLoss = packet.Data.LineOfSightLoss,
                            Modulation = (Modulation)packet.Data.Modulation,
                            NoAudioEffects = packet.Data.NoAudioEffects,
                            OriginalClientGuid = packet.Data.OriginalClientGuid,
                            ReceivedRadio = packet.Data.ReceivedRadio,
                            ReceivingPower = packet.Data.RecevingPower,
                            Volume = packet.Data.Volume,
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
                            if (samples.Length < _buffered)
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
                        wantStop = availableSamples == 0 || packet.timestamp > LastAvailableTimestamp; // Actual starvation, nothing we can send.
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

    public DeJitteredTransmission Read(int count)
    {
        var pcmBuffer = new Helpers.PooledArray<float>(count);
        var decoded = Read(pcmBuffer.Span);
        pcmBuffer.Length = decoded;

        return new()
        {
            Descriptor = _descriptor with { },
            PCMMonoAudio = pcmBuffer
        };
    }

    public void AddSamples(ClientAudio audio)
    {
        // External tools (like DCS radio) may send data at their own rhythm.
        // Assuming it's constant (at least), we should be able to honor them just fine.
        //Debug.Assert(jitterBufferAudio.Audio.Length == Constants.OUTPUT_SEGMENT_FRAMES);

        // We cannot decode here since we may have out of order packets...
        // TODO: try/catch.
        var duration = Constants.SamplesToTimeSpan(OpusPacket.GetSamplesCount(audio.EncodedAudio, Constants.OUTPUT_SAMPLE_RATE), Constants.OUTPUT_SAMPLE_RATE);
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
}