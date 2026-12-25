using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Recording;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.Wave;
using NLog;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Providers;

public class RadioMixingProvider : ISampleProvider
{
    private static readonly Logger logger = LogManager.GetCurrentClassLogger();
    private readonly AudioRecordingManager _audioRecordingManager = AudioRecordingManager.Instance;

    private readonly RadioToneProvider _toneProvider = new();
    private readonly CachedAudioEffectProvider _cachedAudioEffectsProvider;
    private readonly BufferedWaveProvider effectsBuffer;
    private readonly ISampleProvider effectsProvider;


    private readonly ClientEffectsPipeline pipeline = new();

    private readonly ProfileSettingsStore profileSettings =
        GlobalSettingsStore.Instance.ProfileSettingsStore;

    private readonly int radioId;
    private readonly List<ClientAudioProvider> sources;

    private Modulation lastModulation = Modulation.DISABLED;

    private float[] mixBuffer;
    private int availableInBuffer = 0;

    //  private readonly WaveFileWriter waveWriter;
    public RadioMixingProvider(WaveFormat waveFormat, int radioId)
    {
        if (waveFormat.Encoding != WaveFormatEncoding.IeeeFloat)
            throw new ArgumentException("Mixer wave format must be IEEE float");

        this.radioId = radioId;
        sources = new List<ClientAudioProvider>();
        WaveFormat = waveFormat;

        //5 seconds worth of buffer
        effectsBuffer = new(WaveFormat, TimeSpan.FromSeconds(5))
        {
            ReadFully = false,
            DiscardOnBufferOverflow = true
        };
        effectsProvider = effectsBuffer.ToSampleProvider();
        _cachedAudioEffectsProvider = CachedAudioEffectProvider.Instance;
        ;

        //   waveWriter = new NAudio.Wave.WaveFileWriter($@"C:\\temp\\output{Guid.NewGuid()}.wav", new WaveFormat(AudioManager.OUTPUT_SAMPLE_RATE, 2));
    }

    /// <summary>
    ///     The output WaveFormat of this sample provider
    /// </summary>
    public WaveFormat WaveFormat { get; }

    private DCSRadio Radio => ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId];

    private bool transmitting = false;

    /// <summary>
    ///     Reads samples from this sample provider
    /// </summary>
    /// <param name="buffer">Sample buffer</param>
    /// <param name="offset">Offset into sample buffer</param>
    /// <param name="count">Number of samples required</param>
    /// <returns>Number of samples read</returns>
    public int Read(Span<float> buffer)
    {
        var totalRequestedSamples = buffer.Length;

        // Check for transmission edge (rising or falling).
        var wasSending = transmitting;
        var sending = Radio.IsSending;

        if (sending ^ wasSending)
        {
            if (radioId == ClientStateSingleton.Instance.SelectedRadioIndex || (radioId == 0 && Radio.modulation == Modulation.INTERCOM))
            {
                if (sending)
                {
                    // Rising
                    PlaySoundEffectStartTransmit(Radio.enc, Radio.volume, Radio.modulation);
                }
                else
                {
                    // Falling
                    PlaySoundEffectEndTransmit(Radio.volume, Radio.modulation);
                }
            }

            transmitting = sending;
        }

        // Read effects.
        buffer = buffer.Slice(ReadEffects(buffer));

        // Read any available audio that we have queued up.
        buffer = buffer.Slice(ReadMixBuffer(buffer));

        // Are we starved? Rehydrate.
        if (!buffer.IsEmpty)
        {
            List<TransmissionSegment> segments = null; 

            // Update sources by queueing incoming audio.
            var ky58Tone = false;
            var longestSegmentLength = 0;
            lock (sources)
            {
                if (sources.Count > 0)
                {
                    segments = new(sources.Count);
                    var index = sources.Count - 1;
                    var desired = buffer.Length;
                    while (index >= 0)
                    {
                        var source = sources[index];

                        // #TODO: Should run TX effect chain per ClientAudioProvider, then mixdown.
                        // Read from the source, which should dejitter + transform the audio.
                        // Then have this radio run its mixer.
                        try
                        {
                            var segment = source.Read(radioId, desired);
                            if (segment != null)
                            {
                                segments.Add(segment);
                                longestSegmentLength = Math.Max(longestSegmentLength, segment.Audio.Length);
                                if (segment.Descriptor.Decryptable)
                                {
                                    ky58Tone = segment.Descriptor.Encryption > 0;

                                    if (!segment.Descriptor.IsSecondary)
                                    {
                                        ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].IsReceiving = true;
                                        ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].ReceivedFrom = segment.Descriptor.Guid;
                                    }
                                    else
                                    {
                                        ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].IsReceivingSecondary = true;
                                        ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].ReceivedSecondaryFrom = segment.Descriptor.Guid;
                                    }
                                }
                            }
                        }
                        catch (Exception e)
                        {
                            logger.Error("Error reading from source: ", e);
                        }


                        index--;
                    }
                }
            }

            var hasIncomingAudio = segments?.Count > 0;

            //copy to the recording service - as we have everything we need to know about the audio
            //at this point
            if (hasIncomingAudio)
            {
                _audioRecordingManager.AppendClientAudio(radioId, segments);
            }

            // #FIXME: Should copy into mixBuffer, and use that throughout as our primary mixdown here.
            _toneProvider.Update(hasIncomingAudio || availableInBuffer > 0, ky58Tone, lastModulation);
            buffer = buffer.Slice(_toneProvider.Read(MemoryMarshal.AsBytes(buffer)) / 4);

            // Queue new audio (if any).
            if (hasIncomingAudio)
            {
                try
                {
                    // Need to be able to hold whatever is left over + incoming audio.
                    var totalSize = availableInBuffer + longestSegmentLength;
                    if (mixBuffer == null || mixBuffer.Length < totalSize)
                    {
                        Array.Resize(ref mixBuffer, totalSize);
                    }

                    var targetSpan = mixBuffer.AsSpan(availableInBuffer, longestSegmentLength);
                    targetSpan.Clear();


                    // #TODO: pass receiving radio model name.
                    pipeline.ProcessSegments(targetSpan, segments, Radio?.model);

                    foreach (var segment in segments)
                    {
                        using (segment)
                        {
                            // Dispose it.
                        }
                    }
                    segments.Clear();

                    //now clip all mixing
                    AudioManipulationHelper.ClipArray(targetSpan);
                    availableInBuffer += targetSpan.Length;

                    // Drain newly queued audio.
                    buffer = buffer.Slice(ReadMixBuffer(buffer));
                }
                catch (Exception e)
                {
                    logger.Error(e, "Error mixing segments");
                }
            }
        }

        // Did we consume everything? Make sure we don't keep a buffer too big.
        if (mixBuffer != null && availableInBuffer == 0)
        {
            if (mixBuffer.Length > Constants.OUTPUT_SEGMENT_FRAMES)
            {
                Array.Resize(ref mixBuffer, Constants.OUTPUT_SEGMENT_FRAMES);
            }
        }

        // zero out any remaining samples.
        buffer.Clear();

        if (buffer.Length == totalRequestedSamples)
        {
            // Completely dried up, clear the receiving state.
            ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].IsReceiving = false;
            ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].IsReceivingSecondary = false;
            ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].ReceivedFrom = Guid.Empty;
            ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].ReceivedSecondaryFrom = Guid.Empty;
        }

        return totalRequestedSamples;
    }

    /// <summary>
    ///     Adds a new mixer input
    /// </summary>
    /// <param name="mixerInput">Mixer input</param>
    public void AddMixerInput(ClientAudioProvider mixerInput)
    {
        // we'll just call the lock around add since we are protecting against an AddMixerInput at
        // the same time as a Read, rather than two AddMixerInput calls at the same time
        lock (sources)
        {
            sources.Add(mixerInput);
        }
    }

    public void RemoveMixerInput(ClientAudioProvider mixerInput)
    {
        lock (sources)
        {
            sources.Remove(mixerInput);
        }
    }

    /// <summary>
    ///     Removes all mixer inputs
    /// </summary>
    public void RemoveAllMixerInputs()
    {
        lock (sources)
        {
            sources.Clear();
        }
    }

    private int ReadEffects(Span<float> buffer)
    {
        //read
        return effectsProvider.Read(buffer);
    }
    private int ReadMixBuffer(Span<float> buffer)
    {
        // Drain current.
        var samplesRead = Math.Min(buffer.Length, availableInBuffer);
        if (samplesRead > 0)
        {
            mixBuffer.AsSpan(0, samplesRead).CopyTo(buffer);
            availableInBuffer -= samplesRead;
            // Shift elements so that the data available is always at the beginning.
            Array.Copy(mixBuffer, samplesRead, mixBuffer, 0, availableInBuffer);
        }

        return samplesRead;
    }

    private void PlaySoundEffectStartTransmit(bool encrypted, float volume, Modulation modulation)
    {
        lastModulation = modulation;

        if (!profileSettings.GetClientSettingBool(ProfileSettingsKeys.RadioTxEffects_Start)) return;

        var midsTone = profileSettings.GetClientSettingBool(ProfileSettingsKeys.MIDSRadioEffect);

        CachedAudioEffect effect = null;
        if (radioId == 0)
        {
            effect = _cachedAudioEffectsProvider.SelectedIntercomTransmissionStartEffect;
        }
        else if (encrypted && profileSettings.GetClientSettingBool(ProfileSettingsKeys.RadioEncryptionEffects))
        {
            effect = _cachedAudioEffectsProvider.KY58EncryptionTransmitTone;
        }
        else if (modulation == Modulation.MIDS && midsTone)
        {
            effect = _cachedAudioEffectsProvider.MIDSTransmitTone;
        }
        else
        {
            effect = _cachedAudioEffectsProvider.SelectedRadioTransmissionStartEffect;
        }

        if (effect != null && effect.Loaded)
        {
            effectsBuffer.AddSamples(MemoryMarshal.AsBytes(effect.AudioEffectFloat));
        }
    }

    private void PlaySoundEffectEndTransmit(float volume, Modulation modulation)
    {
        lastModulation = modulation;

        if (!profileSettings.GetClientSettingBool(ProfileSettingsKeys.RadioTxEffects_End)) return;

        var midsTone = profileSettings.GetClientSettingBool(ProfileSettingsKeys.MIDSRadioEffect);

        CachedAudioEffect effect = null;
        if (radioId == 0)
        {
            effect = _cachedAudioEffectsProvider.SelectedIntercomTransmissionEndEffect;
        }
        else if (modulation == Modulation.MIDS && midsTone)
        {
            effect = _cachedAudioEffectsProvider.MIDSEndTone;
        }
        else
        {
            effect = _cachedAudioEffectsProvider.SelectedRadioTransmissionEndEffect;
        }

        if (effect != null && effect.Loaded)
        {
            effectsBuffer.AddSamples(MemoryMarshal.AsBytes(effect.AudioEffectFloat));
        }
    }
}