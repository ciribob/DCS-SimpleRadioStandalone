using System;
using System.Buffers;
using System.Collections.Generic;
using System.Collections.Specialized;
using NAudio.SoundFont;
using NAudio.Utils;
using NAudio.Wave;
using NLog;
using SRS.Audio.Effects;
using SRS.Audio.Receiving;
using SRS.Audio.Recording;
using SRS.Protocol;
using SRS.Protocol.Player;

namespace SRS.Audio.Mixing;

internal class RadioMixingProvider : ISampleProvider
{
    private static readonly Logger logger = LogManager.GetCurrentClassLogger();
    private readonly AudioRecordingManager _audioRecordingManager;

    private readonly AudioEffectLibrary _cachedAudioEffectsProvider;
    private readonly CircularFloatBuffer _effectsBuffer;


    private readonly ClientEffectsPipeline _pipeline;

    private readonly IClientAudioContext _context;

    private readonly int _radioId;
    private readonly List<ClientAudioProvider> _sources;

    private Modulation _lastModulation = Modulation.DISABLED;
    private bool IsReceiving { get; set; } = false;

    private float[] _mixBuffer;
    private int _availableInBuffer = 0;

    //  private readonly WaveFileWriter waveWriter;
    public RadioMixingProvider(WaveFormat waveFormat, int radioId, IClientAudioContext context, AudioRecordingManager recording)
    {
        if (waveFormat.Encoding != WaveFormatEncoding.IeeeFloat)
            throw new ArgumentException("Mixer wave format must be IEEE float");

        _radioId = radioId;
        _audioRecordingManager = recording;
        _context = context;
        _pipeline = new ClientEffectsPipeline(context);
        _sources = new List<ClientAudioProvider>();
        WaveFormat = waveFormat;

        //5 seconds worth of buffer
        _effectsBuffer = new CircularFloatBuffer(WaveFormat.SampleRate * 5);
        _cachedAudioEffectsProvider = context.Sounds.Effects;

        //   waveWriter = new NAudio.Wave.WaveFileWriter($@"C:\\temp\\output{Guid.NewGuid()}.wav", new WaveFormat(AudioManager.OUTPUT_SAMPLE_RATE, 2));
    }

    /// <summary>
    ///     The output WaveFormat of this sample provider
    /// </summary>
    public WaveFormat WaveFormat { get; }

    /// <summary>
    ///     Reads samples from this sample provider
    /// </summary>
    /// <param name="buffer">Sample buffer</param>
    /// <param name="offset">Offset into sample buffer</param>
    /// <param name="count">Number of samples required</param>
    /// <returns>Number of samples read</returns>
    public int Read(float[] buffer, int offset, int count)
    {
        var floatPool = ArrayPool<float>.Shared;
        // Accumulate in local mono buffer before switching to stereo.
        //ask for count/2 as the source is MONO but the request for this is STEREO
        var monoBufferLength = count / 2; // Array pool can give us an array that is larger.
        var monoBuffer = floatPool.Rent(monoBufferLength);
       
        Array.Clear(monoBuffer, 0, monoBufferLength);

        // Read effects.
        var monoOffset = ReadEffects(monoBuffer, 0, monoBufferLength);

        // Read any available audio that we have queued up.
        monoOffset += ReadMixBuffer(monoBuffer, monoOffset, monoBufferLength - monoOffset);

        // Are we starved? Rehydrate.
        if (monoOffset < monoBufferLength)
        {
            List<TransmissionSegment> segments = null; 

            // Update sources by queueing incoming audio.
            var ky58Tone = false;
            var longestSegmentLength = 0;
            lock (_sources)
            {
                if (_sources.Count > 0)
                {
                    segments = new(_sources.Count);
                    var index = _sources.Count - 1;
                    var desired = monoBufferLength - monoOffset;
                    while (index >= 0)
                    {
                        var source = _sources[index];

                        // #TODO: Should run TX effect chain per ClientAudioProvider, then mixdown.
                        // Read from the source, which should dejitter + transform the audio.
                        // Then have this radio run its mixer.
                        try
                        {
                            var segment = source.Read(_radioId, desired);
                            if (segment != null)
                            {
                                segments.Add(segment);
                                longestSegmentLength = Math.Max(longestSegmentLength, segment.Audio.Length);
                                if (segment.Decryptable && segment.HasEncryption)
                                {
                                    ky58Tone = true;
                                }
                            }
                        }
                        catch (Exception e)
                        {
                            logger.Error(e, "Error reading from source");
                        }


                        index--;
                    }
                }
                
            }

            var hasIncomingAudio = segments?.Count > 0;
            // for the start and end tones
            if (hasIncomingAudio) _lastModulation = segments[0].Modulation;

            //copy to the recording service - as we have everything we need to know about the audio
            //at this point
            if (hasIncomingAudio)
            {
                _audioRecordingManager.AppendClientAudio(_radioId, segments);
            }

            // #FIXME: Should copy into mixBuffer, and use that throughout as our primary mixdown here.
            monoOffset += HandleStartEndTones(hasIncomingAudio || _availableInBuffer > 0, ky58Tone, monoBuffer, monoOffset, monoBufferLength - monoOffset);

            // Queue new audio (if any).
            if (hasIncomingAudio)
            {
                try
                {
                    // Need to be able to hold whatever is left over + incoming audio.
                    var totalSize = _availableInBuffer + longestSegmentLength;
                    if (_mixBuffer == null || _mixBuffer.Length < totalSize)
                    {
                        Array.Resize(ref _mixBuffer, totalSize);
                    }

                    var targetSpan = _mixBuffer.AsSpan(_availableInBuffer, longestSegmentLength);
                    targetSpan.Clear();


                    // #TODO: pass receiving radio model name.
                    _pipeline.ProcessSegments(targetSpan, segments, null);

                    //now clip all mixing
                    SampleMath.ClipArray(targetSpan);
                    _availableInBuffer += targetSpan.Length;

                    // Drain newly queued audio.
                    monoOffset += ReadMixBuffer(monoBuffer, monoOffset, monoBufferLength - monoOffset);
                }
                catch (Exception e)
                {
                    logger.Error(e, "Error mixing segments");
                }
            }
        }

        // Did we consume everything? Make sure we don't keep a buffer too big.
        if (_mixBuffer != null && _availableInBuffer == 0)
        {
            if (_mixBuffer.Length > Constants.OUTPUT_SEGMENT_FRAMES)
            {
                Array.Resize(ref _mixBuffer, Constants.OUTPUT_SEGMENT_FRAMES);
            }
        }


        if (monoOffset > 0)
        {
             // We have available data, make it stereo and copy to target.
            SeparateAudio(monoBuffer, 0, monoOffset, buffer, offset, _radioId);
        }

        floatPool.Return(monoBuffer);
        return monoOffset * 2; // double because of mono -> stereo.
    }

    /// <summary>
    ///     Adds a new mixer input
    /// </summary>
    /// <param name="mixerInput">Mixer input</param>
    public void AddMixerInput(ClientAudioProvider mixerInput)
    {
        // we'll just call the lock around add since we are protecting against an AddMixerInput at
        // the same time as a Read, rather than two AddMixerInput calls at the same time
        lock (_sources)
        {
            _sources.Add(mixerInput);
        }
    }

    public void RemoveMixerInput(ClientAudioProvider mixerInput)
    {
        lock (_sources)
        {
            _sources.Remove(mixerInput);
        }
    }

    /// <summary>
    ///     Removes all mixer inputs
    /// </summary>
    public void RemoveAllMixerInputs()
    {
        lock (_sources)
        {
            _sources.Clear();
        }
    }

    /// <summary>Forgets what hasn't been played. Only for the thread that reads.</summary>
    public void Clear()
    {
        _effectsBuffer.Reset();
        _availableInBuffer = 0;
    }

    private int HandleStartEndTones(bool isActive, bool encryption, float[] buffer, int offset, int count)
    {
        if (isActive ^ IsReceiving)
        {
            // State change.
            if (isActive)
            {
                // Start
                _effectsBuffer.Reset(); // In case we were playing the end tone, cut it short.
                PlaySoundEffectStartReceive(encryption, _lastModulation);
                IsReceiving = true;
            }
            else
            {
                IsReceiving = false;
                // end.
                //TODO not sure about simultaneous
                //We used to have this logic https://github.com/ciribob/DCS-SimpleRadioStandalone/blob/cd8fcbf7e2b2fafcf30875fc958276e3083e0ebb/DCS-SR-Client/Network/VoiceConnection.cs#L135
                //if (!radioReceivingState.IsSimultaneous)
                PlaySoundEffectEndReceive(_lastModulation);
            }
        }

        return ReadEffects(buffer, offset, count);
    }

    private int ReadEffects(float[] buffer, int offset, int count)
    {
        //read
        var outputSamples = Math.Min(_effectsBuffer.Count, count);
        if (outputSamples > 0)
        {
            outputSamples = _effectsBuffer.Read(buffer, offset, outputSamples);
        }

        return outputSamples;
    }
    private int ReadMixBuffer(float[] buffer, int offset, int count)
    {
        // Drain current.
        var samplesRead = Math.Min(count, _availableInBuffer);
        if (samplesRead > 0)
        {
            Array.Copy(_mixBuffer, 0, buffer, offset, samplesRead);
            _availableInBuffer -= samplesRead;
            // Shift elements so that the data available is always at the beginning.
            Array.Copy(_mixBuffer, samplesRead, _mixBuffer, 0, _availableInBuffer);
        }

        return samplesRead;
    }

    private void PlaySoundEffectEndReceive(Modulation modulation)
    {
        if (!_context.Effects.RadioRxEndEffect) return;

        var midsTone = _context.Effects.MidsRadioEffect;

        if (_radioId == 0)
        {
            var effect = _cachedAudioEffectsProvider.IntercomEnd(_context.Effects.IntercomEndSound);
            if (effect.Loaded) _effectsBuffer.Write(effect.AudioEffectFloat, 0, effect.AudioEffectFloat.Length);
        }
        else if (modulation == Modulation.MIDS && midsTone)
        {
            //end receive tone for MIDS
            var effect = _cachedAudioEffectsProvider.MIDSEndTone;
            if (effect.Loaded) _effectsBuffer.Write(effect.AudioEffectFloat, 0, effect.AudioEffectFloat.Length);
        }
        else
        {
            var effect = _cachedAudioEffectsProvider.RadioEnd(_context.Effects.RadioEndSound);
            if (effect.Loaded) _effectsBuffer.Write(effect.AudioEffectFloat, 0, effect.AudioEffectFloat.Length);
        }
    }

    public void PlaySoundEffectStartReceive(bool encrypted, Modulation modulation)
    {
        if (!_context.Effects.RadioRxStartEffect) return;

        var midsTone = _context.Effects.MidsRadioEffect;

        if (modulation == Modulation.MIDS && midsTone)
            //no tone for MIDS
            return;


        if (_radioId == 0)
        {
            var effect = _cachedAudioEffectsProvider.IntercomStart(_context.Effects.IntercomStartSound);
            if (effect.Loaded) _effectsBuffer.Write(effect.AudioEffectFloat, 0, effect.AudioEffectFloat.Length);
        }
        else if (encrypted &&
                 _context.Effects.RadioEncryptionEffects)
        {
            var effect = _cachedAudioEffectsProvider.KY58EncryptionEndTone;
            if (effect.Loaded) _effectsBuffer.Write(effect.AudioEffectFloat, 0, effect.AudioEffectFloat.Length);
        }
        else
        {
            var effect = _cachedAudioEffectsProvider.RadioStart(_context.Effects.RadioStartSound);
            if (effect.Loaded) _effectsBuffer.Write(effect.AudioEffectFloat, 0, effect.AudioEffectFloat.Length);
        }
    }

    public void PlaySoundEffectStartTransmit(bool encrypted, Modulation modulation)
    {
        _lastModulation = modulation;

        if (!_context.Effects.RadioTxStartEffect) return;

        var midsTone = _context.Effects.MidsRadioEffect;

        if (_radioId == 0)
        {
            var effect = _cachedAudioEffectsProvider.IntercomStart(_context.Effects.IntercomStartSound);
            if (effect.Loaded) _effectsBuffer.Write(effect.AudioEffectFloat, 0, effect.AudioEffectFloat.Length);
        }
        else if (encrypted && _context.Effects.RadioEncryptionEffects)
        {
            var effect = _cachedAudioEffectsProvider.KY58EncryptionTransmitTone;
            if (effect.Loaded) _effectsBuffer.Write(effect.AudioEffectFloat, 0, effect.AudioEffectFloat.Length);
        }
        else if (modulation == Modulation.MIDS && midsTone)
        {
            var effect = _cachedAudioEffectsProvider.MIDSTransmitTone;
            if (effect.Loaded) _effectsBuffer.Write(effect.AudioEffectFloat, 0, effect.AudioEffectFloat.Length);
        }
        else
        {
            var effect = _cachedAudioEffectsProvider.RadioStart(_context.Effects.RadioStartSound);

            if (effect.Loaded) _effectsBuffer.Write(effect.AudioEffectFloat, 0, effect.AudioEffectFloat.Length);
        }
    }

    public void PlaySoundEffectEndTransmit(Modulation modulation)
    {
        _lastModulation = modulation;

        if (!_context.Effects.RadioTxEndEffect) return;

        var midsTone = _context.Effects.MidsRadioEffect;

        if (_radioId == 0)
        {
            var effect = _cachedAudioEffectsProvider.IntercomEnd(_context.Effects.IntercomEndSound);
            if (effect.Loaded) _effectsBuffer.Write(effect.AudioEffectFloat, 0, effect.AudioEffectFloat.Length);
        }
        else if (modulation == Modulation.MIDS && midsTone)
        {
            var effect = _cachedAudioEffectsProvider.MIDSEndTone;
            if (effect.Loaded) _effectsBuffer.Write(effect.AudioEffectFloat, 0, effect.AudioEffectFloat.Length);
        }
        else
        {
            var effect = _cachedAudioEffectsProvider.RadioEnd(_context.Effects.RadioEndSound);
            if (effect.Loaded) _effectsBuffer.Write(effect.AudioEffectFloat, 0, effect.AudioEffectFloat.Length);
        }
    }


    public void SeparateAudio(float[] srcFloat, int srcOffset, int srcCount, float[] dstFloat, int dstOffset,
        int radioId)
    {
        CreateBalancedMix(srcFloat, srcOffset, srcCount, dstFloat, dstOffset, _context.Effects.Balance(radioId));
    }

    public static void CreateBalancedMix(float[] srcFloat, int srcOffset, int srcCount, float[] dstFloat,
        int dstOffset, float balance)
    {
        balance = Math.Clamp(balance, -1f, 1f);
        var left = (1.0f - balance) / 2.0f;
        var right = 1.0f - left;

        //temp set of mono floats
        for (var i = 0; i < srcCount; ++i)
        {
            dstFloat[dstOffset + 2 * i] = srcFloat[srcOffset + i] * left;
            dstFloat[dstOffset + 2 * i + 1] = srcFloat[srcOffset + i] * right;
        }
    }
}