using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Opus.Core;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Utility.Speex;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace Ciribob.DCS.SimpleRadio.Standalone.Common.Models
{
    using VoicePacketJitter = JitterBuffer<UDPVoicePacket>;
#if false
    /// <summary>
    /// Reorders incoming voice packet, provides concealment and caching in case of underreads.
    /// </summary>
    public class VoicePacketJitterBuffer
    {
        /// <summary>
        /// Audio may span different settings,
        /// for instance if the emitter changed frequency, or started multicasting.
        /// </summary>
        /// <param name="Range">Sample range being affected</param>
        /// <param name="Channels">Carriers being used for the range.</param>
        /// <param name="Passthrough">Set if further audio processing is not desired.</param>
        public record struct AudioSettings(Range Range, CarrierDescriptor[] Channels, bool Passthrough = false);

        private readonly Lock _lock = new();

        // jitter expresses in time units.
        // Here you cannot really ask *less* than this constant.
        private readonly VoicePacketJitter _jitter = new(Constants.OUTPUT_AUDIO_LENGTH_MS);

        private OpusDecoder _decoder = OpusDecoder.Create(Constants.OUTPUT_SAMPLE_RATE, 1);
        private float[] _samples = new float[Constants.OUTPUT_SEGMENT_FRAMES];
        private int _buffered = 0;
        private List<CarrierDescriptor> _activeChannels = new();

        /// <summary>
        /// Highest received timestamp.
        /// Used to infer when the stream has most likely terminated.
        /// </summary>
        private double LastAvailableTimestamp;

        /// <summary>
        /// Inserts a voice packet in the list.
        /// </summary>
        /// <param name="voicePacket">Packet to add.</param>
        public void Put(UDPVoicePacket voicePacket)
        {
            // We cannot decode here since we may have out of order packets...
            // TODO: try/catch.
            var duration = Constants.SamplesToTimeSpan(OpusPacket.GetSamplesCount(voicePacket.AudioPart1Bytes, Constants.OUTPUT_SAMPLE_RATE), Constants.OUTPUT_SAMPLE_RATE);
            var packet = new VoicePacketJitter.Packet
            {
                Data = voicePacket,

                // FIXME: Could use time or sample count here, which should be a better approximation.
                // And if we ask for a longer duration that crosses over a change in parameters,
                // Starve the first part for consistency?
                // Guesstimate the packet sizes are constant.
                timestamp = (long)voicePacket.PacketNumber * (long)duration.TotalMilliseconds,
                span = (long)duration.TotalMilliseconds
            };
            LastAvailableTimestamp = Math.Max(LastAvailableTimestamp, packet.timestamp);
            lock (_lock)
            {
                _jitter.Put(packet);
            }
        }

        // We actually want to return a form of list there
        // At least we need the transmission 'settings' per range of samples.
        // Maybe that's the returned value? List<Settings>
        // Settings { Range Range; <Everything needed from UDPVoicePacket> }?
        // If you want to know the total decoded - inspect the end of range of the last item in the list.


        /// <summary>
        /// Pulls samples from the buffer.
        /// Hands out the list of AudioSettings per range of samples.
        /// </summary>
        /// <param name="samples">output samples</param>
        /// <returns></returns>
        public IList<AudioSettings> Read(Span<float> samples)
        {
            var result = new List<AudioSettings>();

            // First, drain from what we have currently buffered.
            var totalDecoded = DrainFromCache(samples);
            Index rangeStart = 0;
            
            while (totalDecoded < samples.Length)
            {
                Debug.Assert(_buffered == 0);
                var wantStop = false;

                // If we're entering here, then we've drained any pending audio.
                // Hydrate from the jitter queue best we can.
                var destination = samples.Slice(totalDecoded);
                var desiredDuration = Constants.SamplesToTimeSpan(destination.Length, _decoder.OutputSamplingRate);
                switch (Get(out var packet, desiredDuration))
                {
                    case VoicePacketJitter.Status.OK:
                        {
                            var availableSamples = TimeSpan.FromMilliseconds(packet.span).TotalSamples(_decoder.OutputSamplingRate);
                            var channels = BuildChannels(packet.Data);
                            if (!channels.SequenceEqual(_activeChannels))
                            {
                                // Channels changed! Need to terminate the current range and set up a new one.
                                result.Add(new()
                                {
                                    Range = rangeStart..totalDecoded,
                                    Channels = _activeChannels.ToArray()
                                });

                                // New range starts at the last element of the previous one, and is empty.
                                rangeStart = totalDecoded;
                                _activeChannels = channels;
                            }

                            if (availableSamples <= destination.Length)
                            {
                                // Will consume the whole packet - direct to target.
                                var decoded = _decoder.DecodeFloat(packet.Data.AudioPart1Bytes, destination.Slice(0, availableSamples));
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

                                _buffered = _decoder.DecodeFloat(packet.Data.AudioPart1Bytes, _samples.AsSpan(0, availableSamples));
                                Debug.Assert(_buffered == availableSamples);

                                var copied = DrainFromCache(destination);
                                Debug.Assert(copied == destination.Length);

                                totalDecoded += copied;

                                // The packet had more audio than the caller was able to chew - we should be exiting the loop.
                            }
                        }
                        break;

                    case VoicePacketJitter.Status.Insertion:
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
                    case VoicePacketJitter.Status.Missing:
                        {
                            var availableSamples = TimeSpan.FromMilliseconds(packet.span).TotalSamples(_decoder.OutputSamplingRate);
                            // Starving if we are processing missed packets in the future.
                            // TODO: We should account for network stability and predictability here as well.
                            // For instance, if packets constantly arrive out of order we may want to give a better chance.
                            wantStop = availableSamples == 0 || packet.timestamp > LastAvailableTimestamp; // Actual starvation, nothing we can send.
                            if (!wantStop)
                            {
                                // Proper missing packet - need to tell the decoder.
                                // Decoder wants a multiple of 2.5ms frame, and only specific ones.
                                var frameSize = 0;
                                foreach (var frameMS in new[] { 120, 60, 40, 20, 10, 5, 2.5 })
                                {
                                    var frameSamples = TimeSpan.FromMilliseconds(frameMS).TotalSamples(_decoder.OutputSamplingRate);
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

            if (totalDecoded > rangeStart.Value)
            {
                // Leftover non-empty range, add to the results.
                result.Add(new()
                {
                    Range = rangeStart..totalDecoded,
                    Channels = _activeChannels.ToArray()
                });
            }

            return result;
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

        private VoicePacketJitter.Status Get(out VoicePacketJitter.Packet packet, TimeSpan desired)
        {
            lock (_lock)
            {
                var status = _jitter.Get((int)desired.TotalMilliseconds, out packet);
                _jitter.Tick();
                return status;
            }
        }

        private List<CarrierDescriptor> BuildChannels(UDPVoicePacket packet)
        {
            var result = new List<CarrierDescriptor>(packet.Frequencies.Length);
            for (var i = 0; i < packet.Frequencies.Length; ++i)
            {
                result.Add(new()
                {
                    Frequency = packet.Frequencies[i],
                    Modulation = (Modulation)packet.Modulations[i],
                    EncryptionKey = packet.Encryptions[i]
                });
            }

            result.Sort();

            return result;
        }
    }
#endif
}
