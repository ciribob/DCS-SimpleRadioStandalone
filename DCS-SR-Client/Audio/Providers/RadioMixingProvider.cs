using Ciribob.DCS.SimpleRadio.Standalone.Client.Network.DCS.Models.DCSState;
using Ciribob.DCS.SimpleRadio.Standalone.Client.Singletons;
using Ciribob.DCS.SimpleRadio.Standalone.Common;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Providers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Audio.Recording;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Helpers;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Models.Player;
using Ciribob.DCS.SimpleRadio.Standalone.Common.Settings;
using NAudio.Wave;
using NLog;
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Ciribob.DCS.SimpleRadio.Standalone.Client.Audio.Providers;

public sealed class RadioMixingProvider : ISampleProvider, ITransmissionFrameSink, IDisposable
{
    private static readonly Logger logger = LogManager.GetCurrentClassLogger();
    private readonly AudioRecordingManager _audioRecordingManager = AudioRecordingManager.Instance;

    private readonly RadioToneProvider _toneProvider = new();
    private readonly CachedAudioEffectProvider _cachedAudioEffectsProvider;
    private readonly BufferedWaveProvider effectsBuffer;
    private readonly ISampleProvider effectsProvider;


    private readonly ClientEffectsPipeline pipeline = new();

    // Recording path can filter out audio, and therefore needs its own fx chain to stay coherent.
    private readonly ClientEffectsPipeline recorderTapPipeline = new();

    private readonly int radioId;

    private Modulation lastModulation = Modulation.DISABLED;

    private float[] mixBuffer;
    private int availableInBuffer = 0;

    private sealed record Settings(
    bool RadioTxEffectsStart,
    bool RadioTxEffectsEnd,
    bool MidsRadioEffect,
    bool RadioEncryptionEffects)
    {
        public static Settings Load(ProfileSettingsStore store) => new(
            store.GetClientSettingBool(ProfileSettingsKeys.RadioTxEffects_Start),
            store.GetClientSettingBool(ProfileSettingsKeys.RadioTxEffects_End),
            store.GetClientSettingBool(ProfileSettingsKeys.MIDSRadioEffect),
            store.GetClientSettingBool(ProfileSettingsKeys.RadioEncryptionEffects));
    }

    private Settings settings;

    private INoiseProvider AmbientNoiseProvider { get; init; }
    private INoiseProvider SelfNoiseProvider { get; init; }

    //  private readonly WaveFileWriter waveWriter;
    public RadioMixingProvider(WaveFormat waveFormat, int radioId)
    {
        if (waveFormat.Encoding != WaveFormatEncoding.IeeeFloat)
            throw new ArgumentException("Mixer wave format must be IEEE float");

        this.radioId = radioId;
        WaveFormat = waveFormat;

        //5 seconds worth of buffer
        effectsBuffer = new(WaveFormat, TimeSpan.FromSeconds(5))
        {
            ReadFully = false,
            DiscardOnBufferOverflow = true
        };
        effectsProvider = effectsBuffer.ToSampleProvider();
        _cachedAudioEffectsProvider = CachedAudioEffectProvider.Instance;
        SelfNoiseProvider = new RadioDeviceNoiseProvider()
        {
            SampleRate = WaveFormat.SampleRate
        };

        AmbientNoiseProvider = new ITU_P372_18_NoiseProvider()
        {
            SampleRate = WaveFormat.SampleRate
        };

        var profileSettings = GlobalSettingsStore.Instance.ProfileSettingsStore;
        profileSettings.OnSettingChanged += OnProfileSettingChanged;
        settings = Settings.Load(profileSettings);

        //   waveWriter = new NAudio.Wave.WaveFileWriter($@"C:\\temp\\output{Guid.NewGuid()}.wav", new WaveFormat(AudioManager.OUTPUT_SAMPLE_RATE, 2));
    }

    private void OnProfileSettingChanged(object store, ProfileSettingsStore.SettingChangedEventArgs e)
    {
        settings = e.Key switch
        {
            ProfileSettingsKeys.RadioTxEffects_Start =>
                settings with { RadioTxEffectsStart = (bool)e.Value },
            ProfileSettingsKeys.RadioTxEffects_End =>
                settings with { RadioTxEffectsEnd = (bool)e.Value },
            ProfileSettingsKeys.MIDSRadioEffect =>
                settings with { MidsRadioEffect = (bool)e.Value },
            ProfileSettingsKeys.RadioEncryptionEffects =>
                settings with { RadioEncryptionEffects = (bool)e.Value },
            _ => settings,
        };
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
            // Process *at least* the desired amount, but don't overshoot too much.
            // Update sources by queueing incoming audio.
            var ky58Tone = false;
            var longestSegmentLength = 0;

            var desiredSampleCount = buffer.Length;
            List<TransmissionFrame> segmentsToProcess = new(segments.Count);
            while (segments.TryDequeue(out var segment))
            {
                longestSegmentLength = Math.Max(longestSegmentLength, segment.Audio.Length);

                var receivedFrom = segment.Receiver.Decryptable ? segment.Guid : Guid.Empty;
                if (segment.Receiver.Decryptable)
                {
                    ky58Tone = segment.Receiver.HasEncryption;

                    if (!segment.Receiver.IsSecondary)
                    {
                        ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].IsReceiving = true;
                        ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].ReceivedFrom = segment.Guid;
                    }
                    else
                    {
                        ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].IsReceivingSecondary = true;
                        ClientStateSingleton.Instance.DcsPlayerRadioInfo.radios[radioId].ReceivedSecondaryFrom = segment.Guid;
                    }
                }

                segmentsToProcess.Add(segment);
            }

            var hasIncomingAudio = segmentsToProcess.Count > 0;

            // #FIXME: Should copy into mixBuffer, and use that throughout as our primary mixdown here.
            _toneProvider.Update(hasIncomingAudio || availableInBuffer > 0, ky58Tone, lastModulation);
            buffer = buffer.Slice(_toneProvider.Read(MemoryMarshal.AsBytes(buffer)) / sizeof(float));

            // Queue new audio (if any).
            if (hasIncomingAudio)
            {
                List<TransmissionFrame> recordableSegments = null;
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

                    using var ambientNoiseBuffer = new PooledArray<float>(longestSegmentLength);
                    using var selfNoiseBuffer = new PooledArray<float>(longestSegmentLength);
                    ambientNoiseBuffer.Length = 0;
                    selfNoiseBuffer.Length = 0;
                    if (Radio != null && Radio.modulation.IsTransmittable())
                    {
                        if (AmbientNoiseProvider != null && Radio.modulation.IsAnalog() && double.IsFinite(Radio.freq) && Radio.freq >= 100_000 /*100kHz*/)
                        {
                            ambientNoiseBuffer.Length = AmbientNoiseProvider.Read(ambientNoiseBuffer.Span, Radio.freq);
                        }

                        if (SelfNoiseProvider != null && !Radio.modulation.IsDigital())
                        {
                            selfNoiseBuffer.Length = SelfNoiseProvider.Read(selfNoiseBuffer.Span, Radio.freq);
                        }
                    }

                    pipeline.ProcessSegments(targetSpan, segmentsToProcess, ambientNoiseBuffer.Span, selfNoiseBuffer.Span, Radio?.model);

                    //now clip all mixing
                    AudioManipulationHelper.ClipArray(targetSpan);
                    availableInBuffer += targetSpan.Length;

                    // Drain newly queued audio.
                    buffer = buffer.Slice(ReadMixBuffer(buffer));

                    // To maintain legacy behavior, recorder does not have tones added in.
                    recordableSegments = _audioRecordingManager.Filter(segmentsToProcess);

                    if (recordableSegments.Count > 0)
                    {
                        using var recorderBuffer = new PooledArray<float>(longestSegmentLength);
                        recorderBuffer.Span.Clear();

                        // Always run so it stays coherent with the main pipeline.
                        // Append client audio will filter based on whether recording is active or not.
                        recorderTapPipeline.ProcessSegments(recorderBuffer.Span, recordableSegments, ambientNoiseBuffer.Span, selfNoiseBuffer.Span, Radio?.model);
                        _audioRecordingManager.AppendClientAudio(recorderBuffer.Span, radioId);
                    }
                }
                catch (Exception e)
                {
                    logger.Error(e, "Error mixing segments");
                }
                finally
                {
                    foreach (var segment in segmentsToProcess)
                    {
                        using (segment)
                        {
                            // Dispose it.
                        }
                    }
                    segmentsToProcess.Clear();

                    if (recordableSegments != null)
                    {
                        foreach (var segment in recordableSegments)
                        {
                            using (segment)
                            {
                                // Dispose it.
                            }
                        }
                    }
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

        if (!settings.RadioTxEffectsStart) return;

        var midsTone = settings.MidsRadioEffect;

        CachedAudioEffect effect = null;
        if (radioId == 0)
        {
            effect = _cachedAudioEffectsProvider.SelectedIntercomTransmissionStartEffect;
        }
        else if (encrypted && settings.RadioEncryptionEffects)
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

        if (!settings.RadioTxEffectsEnd) return;

        var midsTone = settings.MidsRadioEffect;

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
    private Queue<TransmissionFrame> segments = new();
    private bool disposedValue;

    public void AddTransmissionFrame(TransmissionFrame frame)
    {
        segments.Enqueue(frame);
    }

    private void Dispose(bool disposing)
    {
        if (!disposedValue)
        {
            if (disposing)
            {
                while (segments.TryDequeue(out var frame))
                {
                    using (frame)
                    {
                        // dispose.
                    }
                }

                pipeline.Dispose();
                recorderTapPipeline.Dispose();
                GlobalSettingsStore.Instance.ProfileSettingsStore.OnSettingChanged -= OnProfileSettingChanged;
            }

            disposedValue = true;
        }
    }

    public void Dispose()
    {
        // Do not change this code. Put cleanup code in 'Dispose(bool disposing)' method
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    internal void Advance(TimeSpan duration)
    {
        SelfNoiseProvider?.Advance(duration);
        AmbientNoiseProvider?.Advance(duration);
    }
}
